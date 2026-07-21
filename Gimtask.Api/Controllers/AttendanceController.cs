using Gimtask.Api.Data;
using Gimtask.Api.DTOs;
using Gimtask.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;

namespace Gimtask.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AttendanceController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly Gimtask.Api.Services.IHikvisionApiService _hikvisionService;
        private readonly Microsoft.AspNetCore.SignalR.IHubContext<Gimtask.Api.Hubs.AttendanceHub> _hubContext;

        public AttendanceController(AppDbContext context, Gimtask.Api.Services.IHikvisionApiService hikvisionService, Microsoft.AspNetCore.SignalR.IHubContext<Gimtask.Api.Hubs.AttendanceHub> hubContext)
        {
            _context = context;
            _hikvisionService = hikvisionService;
            _hubContext = hubContext;
        }

        // POST: api/attendance/sync-history
        [HttpPost("sync-history")]
        public async Task<IActionResult> SyncHistory([FromBody] SyncHistoryRequest request)
        {
            try
            {
                var events = await _hikvisionService.PullEventsAsync(request.StartTime, request.EndTime);
                
                int newRecords = 0;
                foreach (var ev in events)
                {
                    // Check if record already exists to prevent duplication
                    bool exists = await _context.AttendanceRawLogs.AnyAsync(x => x.EmployeeCode == ev.EmployeeCode && x.ScanTime == ev.ScanTime);
                    if (!exists)
                    {
                        _context.AttendanceRawLogs.Add(ev);
                        newRecords++;
                    }
                }

                if (newRecords > 0)
                {
                    await _context.SaveChangesAsync();
                }

                return Ok(new { success = true, message = $"Synced {newRecords} new records out of {events.Count} total events pulled." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Sync history error: {ex.Message}");
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // GET: api/attendance
        [HttpGet]
        public async Task<IActionResult> GetLogs([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var start = startDate?.Date ?? DateTime.UtcNow.Date;
            var end = endDate?.Date.AddDays(1).AddTicks(-1) ?? DateTime.UtcNow.Date.AddDays(1).AddTicks(-1);
            
            var query = _context.AttendanceRawLogs
                .Where(x => x.ScanTime >= start && x.ScanTime <= end);

            var totalRecords = await query.CountAsync();
            var totalPages = (int)Math.Ceiling(totalRecords / (double)pageSize);

            var logs = await query
                .OrderByDescending(x => x.ScanTime)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var employeeDates = logs.Select(x => new { x.EmployeeCode, Date = x.ScanTime.Date }).Distinct().ToList();
            foreach (var ed in employeeDates)
            {
                var startOfDay = ed.Date;
                var endOfDay = ed.Date.AddDays(1).AddTicks(-1);
                var scans = await _context.AttendanceRawLogs
                    .Where(x => x.EmployeeCode == ed.EmployeeCode && x.ScanTime >= startOfDay && x.ScanTime <= endOfDay)
                    .OrderBy(x => x.ScanTime)
                    .Select(x => new { x.Id, x.ScanTime })
                    .ToListAsync();
                
                if (scans.Any())
                {
                    var firstScanId = scans.First().Id;
                    var lastScanId = scans.Last().Id;
                    
                    foreach (var log in logs.Where(x => x.EmployeeCode == ed.EmployeeCode && x.ScanTime.Date == ed.Date))
                    {
                        var vietnamNow = DateTime.UtcNow.AddHours(7);
                        if (log.Id == firstScanId && log.Id == lastScanId)
                        {
                            if (log.ScanTime.TimeOfDay.Hours < 12) {
                                log.AttendanceStatus = "Check In";
                            } else {
                                if (ed.Date < vietnamNow.Date) {
                                    log.AttendanceStatus = "Check Out";
                                } else {
                                    log.AttendanceStatus = "Check Out Tạm Thời";
                                }
                            }
                        }
                        else if (log.Id == firstScanId)
                        {
                            log.AttendanceStatus = "Check In";
                        }
                        else if (log.Id == lastScanId)
                        {
                            if (ed.Date < vietnamNow.Date) {
                                log.AttendanceStatus = "Check Out";
                            } else {
                                log.AttendanceStatus = "Check Out Tạm Thời";
                            }
                        }
                        else
                        {
                            log.AttendanceStatus = "Break";
                        }
                    }
                }
            }

            return Ok(new
            {
                TotalRecords = totalRecords,
                TotalPages = totalPages,
                CurrentPage = page,
                PageSize = pageSize,
                StartDate = start,
                EndDate = end,
                Data = logs
            });
        }

        // GET: api/attendance/summary
        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate)
        {
            var start = startDate?.Date ?? DateTime.UtcNow.Date;
            var end = endDate?.Date.AddDays(1).AddTicks(-1) ?? DateTime.UtcNow.Date.AddDays(1).AddTicks(-1);

            var logs = await _context.AttendanceRawLogs
                .Where(x => x.ScanTime >= start && x.ScanTime <= end)
                .ToListAsync();

            var summaries = new List<AttendanceSummaryDto>();

            var groupedLogs = logs.GroupBy(x => new { x.EmployeeCode, x.EmployeeName, Date = x.ScanTime.Date });

            foreach (var group in groupedLogs)
            {
                var sortedScans = group.OrderBy(x => x.ScanTime).ToList();
                var firstScan = sortedScans.First().ScanTime;
                var lastScan = sortedScans.Last().ScanTime;

                var summary = new AttendanceSummaryDto
                {
                    EmployeeCode = group.Key.EmployeeCode,
                    EmployeeName = group.Key.EmployeeName,
                    Date = group.Key.Date,
                    CheckIn = firstScan,
                    CheckOut = lastScan,
                    IsMissingCheckIn = false,
                    IsMissingCheckOut = false
                };

                if (firstScan == lastScan)
                {
                    // ScanTime is already stored as Local Time
                    if (firstScan.TimeOfDay.Hours < 12)
                    {
                        var vietnamNow = DateTime.UtcNow.AddHours(7);
                        // If it's today and not yet 17:30, leave CheckOut empty.
                        if (group.Key.Date == vietnamNow.Date && vietnamNow.TimeOfDay.Hours < 17)
                        {
                            summary.CheckOut = null;
                        }
                        else
                        {
                            summary.CheckOut = null;
                            summary.IsMissingCheckOut = true;
                        }
                    }
                    else
                    {
                        summary.CheckIn = null;
                        summary.IsMissingCheckIn = true;
                    }
                }

                summaries.Add(summary);
            }

            return Ok(summaries.OrderByDescending(x => x.Date).ThenBy(x => x.EmployeeCode));
        }

        // GET: api/attendance/picture
        [HttpGet("picture")]
        public async Task<IActionResult> GetPicture([FromQuery] string url)
        {
            if (string.IsNullOrEmpty(url)) return BadRequest("URL is required");

            try
            {
                var imageBytes = await _hikvisionService.GetPictureAsync(url);
                if (imageBytes != null && imageBytes.Length > 0)
                {
                    return File(imageBytes, "image/jpeg");
                }
                return NotFound();
            }
            catch
            {
                return StatusCode(500, "Error fetching picture");
            }
        }

        // POST: api/attendance/receive
        [HttpPost("receive")]
        [Consumes("application/json", "multipart/form-data", "application/x-www-form-urlencoded", "text/plain", "application/xml")]
        public async Task<IActionResult> ReceiveEvent()
        {
            try
            {
                string jsonString = "";

                string pictureUrl = null;
                if (Request.HasFormContentType)
                {
                    var form = await Request.ReadFormAsync();
                    if (form.TryGetValue("event_log", out var eventLogValues))
                    {
                        jsonString = eventLogValues.ToString();
                    }
                    else if (form.Files.Count > 0)
                    {
                        var logFile = form.Files.GetFile("event_log") ?? form.Files.FirstOrDefault(f => f.Name.Contains("event") || f.ContentType.Contains("json"));
                        if (logFile != null)
                        {
                            using var stream = logFile.OpenReadStream();
                            using var reader = new System.IO.StreamReader(stream);
                            jsonString = await reader.ReadToEndAsync();
                        }
                    }
                    
                    // Xử lý lưu ảnh đính kèm (nếu có)
                    var pictureFile = form.Files.FirstOrDefault(f => f.Name != "event_log" && f.ContentType.Contains("image"));
                    if (pictureFile != null && pictureFile.Length > 0)
                    {
                        var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "attendance");
                        Directory.CreateDirectory(uploadsFolder);
                        
                        var uniqueFileName = $"{Guid.NewGuid()}_{pictureFile.FileName}";
                        if (string.IsNullOrEmpty(pictureFile.FileName)) uniqueFileName = $"{Guid.NewGuid()}.jpg";
                        
                        var filePath = Path.Combine(uploadsFolder, uniqueFileName);
                        using (var stream = new FileStream(filePath, FileMode.Create))
                        {
                            await pictureFile.CopyToAsync(stream);
                        }
                        pictureUrl = $"/images/attendance/{uniqueFileName}";
                    }
                }
                else
                {
                    using var reader = new System.IO.StreamReader(Request.Body);
                    jsonString = await reader.ReadToEndAsync();
                }

                Console.WriteLine("=== RAW PAYLOAD FROM HIKVISION DEVICE ===");
                Console.WriteLine(jsonString);
                Console.WriteLine("=========================================");

                System.Text.Json.JsonElement rawPayload;
                try 
                {
                    var doc = System.Text.Json.JsonDocument.Parse(jsonString);
                    rawPayload = doc.RootElement;
                }
                catch
                {
                    return Ok(new { success = false, message = "Could not parse JSON." });
                }

                if (rawPayload.ValueKind != System.Text.Json.JsonValueKind.Object)
                {
                    return Ok(new { success = false, message = "Expected a JSON object but received other format." });
                }

                string employeeNoString = "";
                string personName = "";
                string eventTime = "";
                string deviceSerialNo = "";
                string attendanceStatusString = "";
                int authType = 1; // Mặc định: 1 (Face)

                // 1. Kiểm tra nested object "AccessControllerEvent"
                if (rawPayload.TryGetProperty("AccessControllerEvent", out var accessEvent))
                {
                    // Xử lý an toàn trường employeeNoString (Hỗ trợ cả dạng String lẫn Number)
                    if (accessEvent.TryGetProperty("employeeNoString", out var empNo))
                    {
                        employeeNoString = empNo.ValueKind == System.Text.Json.JsonValueKind.Number
                            ? empNo.GetRawText()
                            : (empNo.GetString() ?? "");
                    }

                    // Lấy tên nhân viên
                    if (accessEvent.TryGetProperty("name", out var name))
                    {
                        personName = name.GetString() ?? "";
                    }

                    // Lấy số serial máy (nay sẽ lấy ipAddress để hiện lên bảng cho dễ nhìn)
                    if (rawPayload.TryGetProperty("ipAddress", out var ipProp))
                    {
                        deviceSerialNo = ipProp.GetString() ?? "";
                    }
                    else if (accessEvent.TryGetProperty("serialNo", out var serial))
                    {
                        deviceSerialNo = serial.ValueKind == System.Text.Json.JsonValueKind.Number
                            ? serial.GetRawText()
                            : (serial.GetString() ?? "");
                    }

                    // Hikvision thường để "dateTime" ngay bên trong AccessControllerEvent
                    if (accessEvent.TryGetProperty("dateTime", out var timeInside))
                    {
                        eventTime = timeInside.GetString() ?? "";
                    }

                    // Phân tích AuthMode dựa vào subEventType (minor code)
                    if (accessEvent.TryGetProperty("subEventType", out var minorProp) && minorProp.TryGetInt32(out int minorVal))
                    {
                        // subEventType 75: Face, 37/38/17: Vân tay, 1/2: Thẻ từ
                        if (minorVal == 75) authType = 1;
                        else if (minorVal == 37 || minorVal == 38 || minorVal == 17) authType = 2;
                        else if (minorVal == 1 || minorVal == 2) authType = 3;
                        else authType = 0; // Khác
                    }
                    else if (accessEvent.TryGetProperty("currentVerifyMode", out var verifyModeProp))
                    {
                        var vm = verifyModeProp.ToString().ToLower();
                        if (vm.Contains("face")) authType = 1;
                        else if (vm.Contains("finger")) authType = 2;
                        else if (vm.Contains("card")) authType = 3;
                    }

                    // Lấy trạng thái điểm danh (Check In / Check Out)
                    if (accessEvent.TryGetProperty("attendanceStatus", out var attStatus))
                    {
                        attendanceStatusString = attStatus.ValueKind == System.Text.Json.JsonValueKind.Number
                            ? attStatus.GetRawText()
                            : (attStatus.GetString() ?? "");
                    }
                }

                // Fallback: Tìm "dateTime" ở root level nếu bên trong AccessControllerEvent không có
                if (string.IsNullOrEmpty(eventTime) && rawPayload.TryGetProperty("dateTime", out var rootTime))
                {
                    eventTime = rootTime.GetString() ?? "";
                }

                // Parse EventTime (ISO 8601)
                DateTime scanTime;
                if (!DateTime.TryParse(eventTime, out scanTime))
                {
                    scanTime = DateTime.UtcNow; // Fallback thời gian hiện tại nếu parse lỗi
                }

                // 3. Xử lý các sự kiện không có mã nhân viên (ví dụ Door Locked / Door Unlocked)
                if (string.IsNullOrEmpty(employeeNoString))
                {
                    int? doorSubEvent = null;
                    if (rawPayload.TryGetProperty("AccessControllerEvent", out var acc) && acc.TryGetProperty("subEventType", out var subProp) && subProp.TryGetInt32(out int sv))
                    {
                        doorSubEvent = sv;
                    }

                    // 76: Face Failed, 38/39/16: Finger Failed, 4/3: Card Failed
                    var validSystemEvents = new[] { 76, 38, 39, 16, 4, 3 };
                    if (doorSubEvent.HasValue && validSystemEvents.Contains(doorSubEvent.Value))
                    {
                        string doorStatus = doorSubEvent == 76 ? "Face Failed" :
                                            (doorSubEvent == 38 || doorSubEvent == 39 || doorSubEvent == 16) ? "Fingerprint Failed" :
                                            (doorSubEvent == 4 || doorSubEvent == 3) ? "Card Failed" : "System Event";
                                            
                        var dummyLog = new Gimtask.Api.Models.AttendanceRawLog
                        {
                            EmployeeCode = "LỖI",
                            EmployeeName = "Người Lạ (Thất Bại)",
                            ScanTime = scanTime,
                            DeviceSerial = deviceSerialNo,
                            AuthMode = 4, // Hệ thống (Error)
                            AttendanceStatus = doorStatus,
                            PictureUrl = pictureUrl
                        };

                        var hubContext = HttpContext.RequestServices.GetService<Microsoft.AspNetCore.SignalR.IHubContext<Gimtask.Api.Hubs.AttendanceHub>>();
                        if (hubContext != null)
                        {
                            await hubContext.Clients.All.SendAsync("ReceiveNewAttendance", dummyLog);
                        }
                    }

                    // Trả về HTTP 200 OK nhưng KHÔNG lưu Database
                    return Ok(new { success = true, message = "Ignored non-employee event (or pushed door event to UI)" });
                }

                // In 1 dòng log tiến độ ra Console để bạn dễ theo dõi nó đang chạy đến tháng mấy năm mấy
                Console.WriteLine($"[Tiến độ xả hàng] Đang lưu log nhân viên: {employeeNoString} - Thời gian quẹt: {scanTime:yyyy-MM-dd HH:mm:ss}");

                // Khởi tạo thực thể Log
                var log = new AttendanceRawLog
                {
                    EmployeeCode = employeeNoString.Trim(),
                    EmployeeName = personName,
                    ScanTime = scanTime,
                    DeviceSerial = deviceSerialNo,
                    AuthMode = authType,
                    AttendanceStatus = attendanceStatusString,
                    PictureUrl = pictureUrl,
                    CreatedAt = DateTime.UtcNow
                };

                // Lưu vào cơ sở dữ liệu Gimtask
                _context.AttendanceRawLogs.Add(log);
                await _context.SaveChangesAsync();

                // Broadcast realtime bằng SignalR xuống client dashboard html
                await _hubContext.Clients.All.SendAsync("ReceiveNewAttendance", log);

                return Ok(new { success = true, message = "Event received" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error processing event: {ex.Message}");
                // Vẫn trả về 200 OK hoặc 500 tùy thuộc vào việc bạn muốn máy thử gửi lại hay không
                return StatusCode(500, "Internal server error");
            }
        }
    }
}

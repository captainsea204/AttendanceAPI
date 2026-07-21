using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Gimtask.Api.Models;
using Microsoft.Extensions.Options;

namespace Gimtask.Api.Services
{
    public interface IHikvisionApiService
    {
        Task<List<AttendanceRawLog>> PullEventsAsync(DateTime startTime, DateTime endTime);
        Task<byte[]> GetPictureAsync(string picUrl);
    }

    public class HikvisionApiService : IHikvisionApiService
    {
        private readonly HttpClient _httpClient;
        private readonly HikvisionSettings _settings;

        public HikvisionApiService(HttpClient httpClient, IOptions<HikvisionSettings> settings)
        {
            _httpClient = httpClient;
            _settings = settings.Value;
        }

        public async Task<byte[]> GetPictureAsync(string picUrl)
        {
            try
            {
                var response = await _httpClient.GetAsync(picUrl);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsByteArrayAsync();
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        public async Task<List<AttendanceRawLog>> PullEventsAsync(DateTime startTime, DateTime endTime)
        {
            var logs = new List<AttendanceRawLog>();
            int currentPosition = 0;
            int maxResults = 30; // Hikvision safe limit
            bool hasMore = true;
            string searchId = Guid.NewGuid().ToString();

            while (hasMore)
            {
                var requestPayload = new
                {
                    AcsEventCond = new
                    {
                        searchID = searchId,
                        searchResultPosition = currentPosition,
                        maxResults = maxResults,
                        major = 5,
                        minor = 0, // 0 means all minor events (required by Hikvision ISAPI)
                        startTime = startTime.ToString("yyyy-MM-ddTHH:mm:sszzz"),
                        endTime = endTime.ToString("yyyy-MM-ddTHH:mm:sszzz")
                    }
                };

                var jsonContent = JsonSerializer.Serialize(requestPayload);
                var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                string url = $"http://{_settings.DeviceIp}/ISAPI/AccessControl/AcsEvent?format=json";

                var response = await _httpClient.PostAsync(url, content);
                response.EnsureSuccessStatusCode();

                var responseString = await response.Content.ReadAsStringAsync();
                
                Console.WriteLine("\n================ [HIKVISION PULL RAW LOG] ================");
                Console.WriteLine(responseString);
                Console.WriteLine("==========================================================\n");

                using var doc = JsonDocument.Parse(responseString);

                if (doc.RootElement.TryGetProperty("AcsEvent", out var acsEvent))
                {
                    int numOfMatches = 0;
                    if (acsEvent.TryGetProperty("numOfMatches", out var numMatchesProp))
                    {
                        numOfMatches = numMatchesProp.GetInt32();
                    }

                    if (acsEvent.TryGetProperty("InfoList", out var infoList))
                    {
                        foreach (var item in infoList.EnumerateArray())
                        {
                    string employeeNo = "";
                    string name = "";
                    string serialNo = "";
                    DateTime scanTime = DateTime.UtcNow;

                    if (item.TryGetProperty("employeeNoString", out var empNo))
                        employeeNo = empNo.ToString();

                    if (item.TryGetProperty("name", out var empName))
                        name = empName.ToString();

                    if (item.TryGetProperty("time", out var timeStr))
                    {
                        if (DateTime.TryParse(timeStr.ToString(), out var parsedTime))
                        {
                            scanTime = parsedTime;
                        }
                    }

                    // Luôn dùng DeviceIp làm thiết bị để đồng nhất với Webhook Real-time
                    serialNo = _settings.DeviceIp;

                    // Determine AuthMode dynamically
                    int authMode = 1; // Default to Face
                    if (item.TryGetProperty("minor", out var minorProp) && minorProp.TryGetInt32(out int minorVal))
                    {
                        if (minorVal == 75) authMode = 1; // Face
                        else if (minorVal == 37 || minorVal == 38 || minorVal == 17) authMode = 2; // Fingerprint
                        else if (minorVal == 1 || minorVal == 2) authMode = 3; // Card
                        else authMode = 0; // Other
                    }
                    else if (item.TryGetProperty("currentVerifyMode", out var verifyModeProp))
                    {
                        var vm = verifyModeProp.ToString().ToLower();
                        if (vm.Contains("face")) authMode = 1;
                        else if (vm.Contains("finger")) authMode = 2;
                        else if (vm.Contains("card")) authMode = 3;
                    }

                    string attStatus = null;
                    if (item.TryGetProperty("attendanceStatus", out var statusProp))
                    {
                        attStatus = statusProp.ValueKind == JsonValueKind.Number 
                            ? statusProp.GetRawText() 
                            : statusProp.GetString();
                    }

                    string picUrl = null;
                    if (item.TryGetProperty("pictureURL", out var picProp))
                    {
                        picUrl = picProp.GetString();
                    }

                    if (!string.IsNullOrEmpty(employeeNo))
                    {
                        logs.Add(new AttendanceRawLog
                        {
                            EmployeeCode = employeeNo,
                            EmployeeName = name,
                            ScanTime = scanTime,
                            DeviceSerial = serialNo,
                            AuthMode = authMode,
                            AttendanceStatus = attStatus,
                            PictureUrl = picUrl,
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                        }
                    }

                    // Check if we need to fetch the next page
                    if (numOfMatches < maxResults || numOfMatches == 0)
                    {
                        hasMore = false;
                    }
                    else
                    {
                        currentPosition += numOfMatches;
                    }
                }
                else
                {
                    hasMore = false;
                }
            }

            return logs;
        }
    }
}

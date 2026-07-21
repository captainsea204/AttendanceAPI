namespace Gimtask.Api.DTOs
{
    public class HikvisionEventPayload
    {
        public string EmployeeNoString { get; set; } // Mã nhân viên quẹt thẻ (Ví dụ: "00000023")
        public string? PersonName { get; set; }      // Tên nhân viên ("CO HANG VS")
        public string EventTime { get; set; }        // Chuỗi ISO 8601 (Ví dụ: "2026-07-16T15:48:32+07:00")
        public string DeviceSerialNo { get; set; }    // Mã serial máy chấm công
        public int? AuthType { get; set; }           // 1 = Face, 2 = Fingerprint
    }
}

namespace Gimtask.Api.DTOs
{
    public class AttendanceSummaryDto
    {
        public string EmployeeCode { get; set; } = string.Empty;
        public string? EmployeeName { get; set; }
        public DateTime Date { get; set; }
        public DateTime? CheckIn { get; set; }
        public DateTime? CheckOut { get; set; }
        public bool IsMissingCheckIn { get; set; }
        public bool IsMissingCheckOut { get; set; }
    }
}

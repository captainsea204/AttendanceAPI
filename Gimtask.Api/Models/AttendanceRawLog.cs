using System;
using System.ComponentModel.DataAnnotations;

namespace Gimtask.Api.Models
{
    public class AttendanceRawLog
    {
        public int Id { get; set; }
        public string EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public DateTime ScanTime { get; set; }
        public string? DeviceSerial { get; set; }
        public int AuthMode { get; set; } // 1 = Khuôn mặt, 2 = Vân tay, 3 = Thẻ
        
        [MaxLength(255)]
        public string? AttendanceStatus { get; set; } // checkIn, checkOut, breakIn, breakOut, etc.
        
        [MaxLength(500)]
        public string? PictureUrl { get; set; } // Đường dẫn lưu ảnh khuôn mặt

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

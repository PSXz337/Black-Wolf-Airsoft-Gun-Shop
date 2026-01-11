using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Falcon1
{
    /// <summary>สถานะผู้ใช้ที่ล็อกอินอยู่ตอนนี้ (อ่านจากทุกหน้าได้)</summary>
    public static class CurrentUser
    {
        public static int Id { get; set; }
        public static string Username { get; set; } = "";
        public static string Role { get; set; } = "";

        public static bool IsLoggedIn =>
            Id > 0 && !string.IsNullOrWhiteSpace(Username);

        public static void Reset()
        {
            Id = 0;
            Username = "";
            Role = "";
        }
    }
}
using System;
using System.Net;
using System.Net.Mail;
using System.Windows;
using MySql.Data.MySqlClient;

namespace Falcon1
{
    public partial class ForgotPass : Window
    {
        private readonly string connStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        private string currentOtp = "";
        private string targetEmail = "";

        public ForgotPass()
        {
            InitializeComponent();
        }

        // ========== ปุ่มส่งรหัส OTP ==========
        private void SendOtp_Click(object sender, RoutedEventArgs e)
        {
            string username = UsernameBox.Text.Trim();
            string email = EmailBox.Text.Trim();

            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(email))
            {
                MessageBox.Show("กรุณากรอก Username และ Email", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using var conn = new MySqlConnection(connStr);
                conn.Open();

                using var cmd = new MySqlCommand(
                    "SELECT id FROM users WHERE username=@u AND email=@e LIMIT 1", conn);
                cmd.Parameters.AddWithValue("@u", username);
                cmd.Parameters.AddWithValue("@e", email);

                var found = cmd.ExecuteScalar();
                if (found == null)
                {
                    MessageBox.Show("ไม่พบบัญชีผู้ใช้นี้", "แจ้งเตือน",
                                    MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // สุ่ม OTP 6 หลัก
                currentOtp = new Random().Next(100000, 999999).ToString();
                targetEmail = email;

                // ส่ง OTP จริงผ่าน Gmail
                SendEmailGmail(email, username, currentOtp);

                MessageBox.Show("ส่งรหัส OTP ไปยังอีเมลเรียบร้อยแล้ว", "สำเร็จ",
                                MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาด: " + ex.Message,
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ========== ฟังก์ชันส่งอีเมล (ใช้ Gmail) ==========
        private void SendEmailGmail(string toEmail, string username, string otp)
        {
            const string SMTP_HOST = "smtp.gmail.com";
            const int SMTP_PORT = 587;
            const bool SMTP_SSL = true;

            // 🧠 ของพี่เอง
            const string SMTP_USER = "kks28158@khukhan.ac.th";
            const string SMTP_PASS = "udct deat jlhz rgbu";

            var from = new MailAddress(SMTP_USER, "Black Wolf OTP Sender");
            var to = new MailAddress(toEmail);

            string subject = "รหัสยืนยัน (OTP) จาก Falcon1";
            string body =
$@"สวัสดี {username},

รหัส OTP ของคุณคือ: {otp}

กรุณากรอกในโปรแกรมภายใน 10 นาที

— Black Wolf Support";

            using var msg = new MailMessage(from, to)
            {
                Subject = subject,
                Body = body,
                IsBodyHtml = false
            };

            using var client = new SmtpClient(SMTP_HOST, SMTP_PORT)
            {
                EnableSsl = SMTP_SSL,
                Credentials = new NetworkCredential(SMTP_USER, SMTP_PASS),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 15000
            };

            client.Send(msg);
        }

        // ========== ปุ่มยืนยันเปลี่ยนรหัสผ่าน ==========
        private void ConfirmReset_Click(object sender, RoutedEventArgs e)
        {
            string otp = OtpBox.Text.Trim();
            string newPass = NewPassBox.Password.Trim();
            string confirm = ConfirmPassBox.Password.Trim();

            if (otp != currentOtp)
            {
                MessageBox.Show("รหัส OTP ไม่ถูกต้อง", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(newPass) || newPass != confirm)
            {
                MessageBox.Show("กรุณากรอกรหัสผ่านใหม่ให้ตรงกัน", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using var conn = new MySqlConnection(connStr);
                conn.Open();

                using var up = new MySqlCommand("UPDATE users SET password=@p WHERE email=@e", conn);
                up.Parameters.AddWithValue("@p", newPass);
                up.Parameters.AddWithValue("@e", targetEmail);
                up.ExecuteNonQuery();

                MessageBox.Show("เปลี่ยนรหัสผ่านเรียบร้อยแล้ว!", "สำเร็จ",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาด: " + ex.Message,
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) => this.Close();
    }
}

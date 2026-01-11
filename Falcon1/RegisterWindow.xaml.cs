using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using MySql.Data.MySqlClient;

namespace Falcon1
{
    public partial class RegisterWindow : Window
    {
        // ✅ เชื่อมต่อฐานข้อมูล (ปรับให้ตรงกับเครื่องพี่)
        private readonly string connStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        public RegisterWindow()
        {
            InitializeComponent();
        }

        // ================= REGISTER BUTTON =================
        private void Register_Click(object sender, RoutedEventArgs e)
        {
            string username = UsernameBox.Text.Trim();
            string password = PasswordBox1.Password.Trim();
            string confirm = PasswordBox2.Password.Trim();
            string email = EmailBox.Text.Trim();
            string phone = PhoneBox.Text.Trim();

            // 1) ตรวจช่องว่าง
            if (new[] { username, password, confirm, email, phone }.Any(string.IsNullOrWhiteSpace))
            {
                MessageBox.Show("กรุณากรอกข้อมูลให้ครบทุกช่อง", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 2) ตรวจรูปแบบ Username (กติกาใหม่)
            if (!IsValidUsername(username))
            {
                MessageBox.Show("Username ต้องเป็นอังกฤษ/ตัวเลขเท่านั้น, มีตัวอักษร ≥4, มีตัวพิมพ์ใหญ่ ≥1 และมีตัวเลข ≥2",
                                "รูปแบบ Username ไม่ถูกต้อง", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 3) ตรวจรูปแบบ Password (คงเดิม)
            if (!IsValidPassword(password))
            {
                MessageBox.Show("Password ต้องยาว ≥ 8 ตัว มีตัวพิมพ์ใหญ่/เล็ก/ตัวเลข อย่างน้อย 1 ตัว",
                                "รูปแบบ Password ไม่ถูกต้อง", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 4) ยืนยันรหัสผ่านตรงกันไหม
            if (password != confirm)
            {
                MessageBox.Show("รหัสผ่านยืนยันไม่ตรงกัน", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 5) ตรวจรูปแบบ Email
            if (!IsValidEmail(email))
            {
                MessageBox.Show("อีเมลไม่ถูกต้อง (เช่น name@domain.tld)", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 6) ตรวจรูปแบบเบอร์โทร
            if (!IsValidPhone(phone))
            {
                MessageBox.Show("เบอร์โทรต้องเป็นตัวเลข 10 หลัก และขึ้นต้นด้วย 0", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // ================= เช็คซ้ำ + บันทึกลงฐานข้อมูล =================
            try
            {
                using (var conn = new MySqlConnection(connStr))
                {
                    conn.Open();

                    // ตรวจ Username ซ้ำ
                    using (var check = new MySqlCommand("SELECT COUNT(*) FROM users WHERE username=@u", conn))
                    {
                        check.Parameters.AddWithValue("@u", username);
                        long exists = Convert.ToInt64(check.ExecuteScalar());
                        if (exists > 0)
                        {
                            MessageBox.Show("Username นี้ถูกใช้แล้ว", "แจ้งเตือน",
                                            MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }

                    // ✅ ตรวจ Email ซ้ำ
                    using (var check = new MySqlCommand("SELECT COUNT(*) FROM users WHERE email=@e", conn))
                    {
                        check.Parameters.AddWithValue("@e", email);
                        long exists = Convert.ToInt64(check.ExecuteScalar());
                        if (exists > 0)
                        {
                            MessageBox.Show("อีเมลนี้ถูกใช้แล้ว", "แจ้งเตือน",
                                            MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }

                    // ✅ ตรวจ Phone ซ้ำ
                    using (var check = new MySqlCommand("SELECT COUNT(*) FROM users WHERE phone=@p", conn))
                    {
                        check.Parameters.AddWithValue("@p", phone);
                        long exists = Convert.ToInt64(check.ExecuteScalar());
                        if (exists > 0)
                        {
                            MessageBox.Show("เบอร์โทรนี้ถูกใช้แล้ว", "แจ้งเตือน",
                                            MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }

                    // ✅ รูป Default ที่โปรแกรมยิงให้เอง
                    string defaultProfile = "Images/profile-picture.png";

                    // ✅ INSERT ลงตาราง (ใช้ profile_path แทน avatar_path)
                    string sql = @"INSERT INTO users 
                                   (username, password, email, phone, role, profile_path)
                                   VALUES (@u, @p, @e, @t, 'User', @profile)";
                    using (var cmd = new MySqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@u", username);
                        cmd.Parameters.AddWithValue("@p", password);   // (ภายหลังสามารถเปลี่ยนเป็น hash)
                        cmd.Parameters.AddWithValue("@e", email);
                        cmd.Parameters.AddWithValue("@t", phone);
                        cmd.Parameters.AddWithValue("@profile", defaultProfile);

                        int rows = cmd.ExecuteNonQuery();
                        if (rows > 0)
                        {
                            MessageBox.Show("สมัครสมาชิกสำเร็จ!", "สำเร็จ",
                                            MessageBoxButton.OK, MessageBoxImage.Information);
                            this.Close();
                        }
                        else
                        {
                            MessageBox.Show("ไม่สามารถสมัครสมาชิกได้", "ผิดพลาด",
                                            MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }
                }
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                // ถ้ามี UNIQUE constraint ที่ username/email/phone ในระดับ DB
                MessageBox.Show("ข้อมูลซ้ำกับในระบบ (Username/Email/Phone)", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาด: " + ex.Message, "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ปุ่มย้อนกลับ
        private void Back_Click(object sender, RoutedEventArgs e) => this.Close();

        // ================= VALIDATORS =================

        // ✨ Username แบบใหม่:
        // - อังกฤษ/ตัวเลขเท่านั้น (A–Z, a–z, 0–9)
        // - "ตัวอักษร" (letters) ≥ 4
        // - ตัวพิมพ์ใหญ่ ≥ 1
        // - ตัวเลข ≥ 2
        private bool IsValidUsername(string u)
        {
            if (string.IsNullOrWhiteSpace(u)) return false;
            if (!Regex.IsMatch(u, @"^[A-Za-z0-9]+$")) return false;

            int letters = u.Count(char.IsLetter);
            int digits = u.Count(char.IsDigit);
            bool hasUpper = u.Any(char.IsUpper);

            return letters >= 4 && hasUpper && digits >= 2;
        }

        private bool IsValidPassword(string p)
        {
            if (p.Length < 8) return false;
            bool hasUpper = p.Any(char.IsUpper);
            bool hasLower = p.Any(char.IsLower);
            bool hasDigit = p.Any(char.IsDigit);
            return hasUpper && hasLower && hasDigit;
        }

        private bool IsValidEmail(string e)
        {
            var re = new Regex(@"^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$");
            return re.IsMatch(e);
        }

        private bool IsValidPhone(string ph)
        {
            var re = new Regex(@"^0\d{9}$");
            return re.IsMatch(ph);
        }
    }
}

using System;
using System.Windows;
using System.Windows.Input;
using MySql.Data.MySqlClient;

namespace Falcon1
{
    public partial class LoginWindow : Window
    {
        private readonly string connStr =
            "server=localhost;user=root;password=;database=gunshopdb;";

        public LoginWindow()
        {
            InitializeComponent();

            // Enter เพื่อเข้าสู่ระบบ
            this.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                    Login_Click(s, new RoutedEventArgs());
            };
        }

        private void Login_Click(object sender, RoutedEventArgs e)
        {
            string username = UsernameBox?.Text?.Trim() ?? string.Empty;
            string password = PasswordBox?.Password?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                MessageBox.Show("กรุณากรอก Username และ Password", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                int userId = 0;
                string dbPass = "";
                string role = "User";

                using (var conn = new MySqlConnection(connStr))
                {
                    conn.Open();

                    const string sql =
                        "SELECT id, password, role FROM users WHERE username = @u LIMIT 1";
                    using var cmd = new MySqlCommand(sql, conn);
                    cmd.Parameters.AddWithValue("@u", username);

                    using var rdr = cmd.ExecuteReader();
                    if (!rdr.Read())
                    {
                        MessageBox.Show("ไม่พบบัญชีผู้ใช้นี้", "เข้าสู่ระบบล้มเหลว",
                                        MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    userId = rdr.IsDBNull(0) ? 0 : rdr.GetInt32(0);
                    dbPass = rdr.IsDBNull(1) ? "" : rdr.GetString(1);
                    role = rdr.IsDBNull(2) ? "User" : rdr.GetString(2);
                }

                // ตรวจรหัสผ่าน
                if (!string.Equals(dbPass, password, StringComparison.Ordinal))
                {
                    MessageBox.Show("รหัสผ่านไม่ถูกต้อง", "เข้าสู่ระบบล้มเหลว",
                                    MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // เก็บสถานะผู้ใช้
                CurrentUser.Id = userId;
                CurrentUser.Username = username;
                CurrentUser.Role = role;

                Console.WriteLine($"[LOGIN] ID={CurrentUser.Id}, USER={CurrentUser.Username}, ROLE={CurrentUser.Role}");

                // เปิดหน้าถัดไปตาม Role (ไม่ใช้ helper)
                Window next =
                    string.Equals(CurrentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase)
                        ? new AdminWindow()
                        : new Main
                        {
                            WindowState = WindowState.Maximized,
                            WindowStartupLocation = WindowStartupLocation.CenterScreen
                        };

                this.Hide();
                next.Owner = this;
                next.Closed += (_, __) => this.Close();
                next.Show();
            }
            catch (MySqlException ex)
            {
                MessageBox.Show("เชื่อมต่อฐานข้อมูลไม่ได้: " + ex.Message, "ข้อผิดพลาด",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาด: " + ex.Message, "ข้อผิดพลาด",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Register_Click(object sender, RoutedEventArgs e)
        {
            var reg = new RegisterWindow { Owner = this };
            reg.ShowDialog();
        }

        private void Forgot_Click(object sender, RoutedEventArgs e)
        {
            var f = new ForgotPass { Owner = this };
    f.ShowDialog();
        }
    }
}
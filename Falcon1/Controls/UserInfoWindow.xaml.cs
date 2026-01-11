using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MySql.Data.MySqlClient;
using System.Text.RegularExpressions;

namespace Falcon1.Controls
{
    public partial class UserInfoWindow : Window
    {
        private readonly string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        private sealed class UserSnapshot
        {
            public string Email { get; init; } = "";
            public string Phone { get; init; } = "";
            public string First { get; init; } = "";
            public string Last { get; init; } = "";
            public string ProfilePath { get; init; } = "";
        }

        private UserSnapshot _orig = new();

        private bool _editMode = false;
        private string _profilePath = "";
        private string? _pendingProfile = null;

        private static readonly string DEFAULT_AVATAR_REL =
            Path.Combine("Images", "Users", "profile-picture.png");

        public UserInfoWindow()
        {
            InitializeComponent();
            Loaded += UserInfoWindow_Loaded;
        }

        private void UserInfoWindow_Loaded(object? sender, RoutedEventArgs e)
        {
            LoadUserFromDb();
            TakeSnapshot();
            SetEditMode(false);
        }

        // ==== Load (ไม่ใช้ Username, ย้าย Email ขึ้นแถวบนแล้ว) ====
        private void LoadUserFromDb()
        {
            using var conn = new MySqlConnection(ConnStr);
            conn.Open();

            const string sql = @"SELECT username,email,phone,first_name,last_name,profile_path
                                 FROM users WHERE id=@id LIMIT 1";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@id", CurrentUser.Id);

            using var rd = cmd.ExecuteReader();
            if (!rd.Read())
            {
                MessageBox.Show("ไม่พบข้อมูลผู้ใช้", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
                return;
            }

            EmailBox.Text = rd["email"]?.ToString() ?? "";
            PhoneBox.Text = rd["phone"]?.ToString() ?? "";
            FirstNameBox.Text = rd["first_name"]?.ToString() ?? "";
            LastNameBox.Text = rd["last_name"]?.ToString() ?? "";

            var dbPath = rd["profile_path"]?.ToString();
            _profilePath = string.IsNullOrWhiteSpace(dbPath) ? DEFAULT_AVATAR_REL : dbPath;

            ApplyAvatarFromRelative(_profilePath);
        }

        private void TakeSnapshot()
        {
            _orig = new UserSnapshot
            {
                Email = EmailBox.Text,
                Phone = PhoneBox.Text,
                First = FirstNameBox.Text,
                Last = LastNameBox.Text,
                ProfilePath = _profilePath
            };
        }

        // ==== Mode ====
        private void SetEditMode(bool on)
        {
            _editMode = on;

            FirstNameBox.IsReadOnly = !on;
            LastNameBox.IsReadOnly = !on;
            EmailBox.IsReadOnly = !on;
            PhoneBox.IsReadOnly = !on;

            ChangePhotoWrap.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

            EditWrap.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            SaveWrap.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            CancelWrap.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

            CloseWrap.Visibility = on ? Visibility.Collapsed : Visibility.Visible;

            SaveBtn.IsEnabled = on;
        }

        // ==== Avatar helpers ====
        private static string RelToAbs(string rel)
        {
            var safe = rel.Replace('/', Path.DirectorySeparatorChar);
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, safe);
        }

        private void ApplyAvatarFromRelative(string? rel)
        {
            try
            {
                var useRel = string.IsNullOrWhiteSpace(rel) ? DEFAULT_AVATAR_REL : rel;
                var abs = RelToAbs(useRel);
                if (!File.Exists(abs)) abs = RelToAbs(DEFAULT_AVATAR_REL);

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(abs, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                AvatarBrush.ImageSource = bmp;
            }
            catch { AvatarBrush.ImageSource = null; }
        }

        private void ApplyAvatarFromAbsolute(string abs)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(abs) || !File.Exists(abs))
                {
                    AvatarBrush.ImageSource = null; return;
                }
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(abs, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                AvatarBrush.ImageSource = bmp;
            }
            catch { AvatarBrush.ImageSource = null; }
        }

        // ==== Buttons ====
        private void EditBtn_Click(object sender, RoutedEventArgs e) => SetEditMode(true);

        private void CancelBtn_Click(object sender, RoutedEventArgs e)
        {
            EmailBox.Text = _orig.Email;
            PhoneBox.Text = _orig.Phone;
            FirstNameBox.Text = _orig.First;
            LastNameBox.Text = _orig.Last;

            _profilePath = _orig.ProfilePath;
            ApplyAvatarFromRelative(_profilePath);

            _pendingProfile = null;
            SetEditMode(false);
        }

        private void SaveBtn_Click(object sender, RoutedEventArgs e)
        {
            // ===== 1) ตรวจรูปแบบแบบบ้าน ๆ ก่อน =====
            string newEmail = EmailBox.Text.Trim();
            string newPhone = PhoneBox.Text.Trim();
            string newFirst = FirstNameBox.Text.Trim();
            string newLast = LastNameBox.Text.Trim();

            if (!IsValidEmail(newEmail))
            {
                MessageBox.Show("รูปแบบอีเมลไม่ถูกต้อง (เช่น name@domain.tld)", "แจ้งเตือน",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!IsValidPhone(newPhone))
            {
                MessageBox.Show("เบอร์โทรต้องขึ้นต้นด้วย 0 และมี 10 หลัก", "แจ้งเตือน",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using var conn = new MySqlConnection(ConnStr);
                conn.Open();

                // ===== 2) เช็คซ้ำใน DB (ยกเว้นตัวเอง) =====
                // Email duplicate?
                using (var chk = new MySqlCommand(
                    "SELECT COUNT(*) FROM users WHERE email=@e AND id<>@id", conn))
                {
                    chk.Parameters.AddWithValue("@e", newEmail);
                    chk.Parameters.AddWithValue("@id", CurrentUser.Id);
                    if (Convert.ToInt64(chk.ExecuteScalar()) > 0)
                    {
                        MessageBox.Show("อีเมลนี้ถูกใช้แล้วในระบบ", "แจ้งเตือน",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }

                // Phone duplicate?
                using (var chk = new MySqlCommand(
                    "SELECT COUNT(*) FROM users WHERE phone=@p AND id<>@id", conn))
                {
                    chk.Parameters.AddWithValue("@p", newPhone);
                    chk.Parameters.AddWithValue("@id", CurrentUser.Id);
                    if (Convert.ToInt64(chk.ExecuteScalar()) > 0)
                    {
                        MessageBox.Show("เบอร์โทรนี้ถูกใช้แล้วในระบบ", "แจ้งเตือน",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }

                using var tx = conn.BeginTransaction();

                // ===== 3) จัดการรูป (ถ้ามีเลือกใหม่) =====
                var newProfileRel = _profilePath;
                if (!string.IsNullOrWhiteSpace(_pendingProfile))
                {
                    if (!File.Exists(_pendingProfile))
                    {
                        MessageBox.Show("ไม่พบไฟล์รูปที่เลือกแล้ว กรุณาเลือกใหม่", "File Missing",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    var relDir = Path.Combine("Images", "Users");
                    var absDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relDir);
                    Directory.CreateDirectory(absDir);

                    var ext = Path.GetExtension(_pendingProfile);
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
                    var newName = $"user_{CurrentUser.Id}_{DateTime.Now:yyyyMMddHHmmss}{ext}";
                    var dest = Path.Combine(absDir, newName);
                    File.Copy(_pendingProfile, dest, true);

                    newProfileRel = Path.Combine(relDir, newName).Replace('\\', '/');
                }

                // ===== 4) UPDATE (ไม่มี username) =====
                const string sql = @"UPDATE users SET
                                        email=@e, phone=@p, first_name=@f, last_name=@l, profile_path=@path
                                     WHERE id=@id";

                using (var cmd = new MySqlCommand(sql, conn, tx))
                {
                    cmd.Parameters.AddWithValue("@e", newEmail);
                    cmd.Parameters.AddWithValue("@p", newPhone);
                    cmd.Parameters.AddWithValue("@f", newFirst);
                    cmd.Parameters.AddWithValue("@l", newLast);
                    cmd.Parameters.AddWithValue("@path",
                        string.IsNullOrWhiteSpace(newProfileRel) ? (object)DBNull.Value : newProfileRel);
                    cmd.Parameters.AddWithValue("@id", CurrentUser.Id);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                // ===== 5) sync UI / snapshot =====
                _profilePath = string.IsNullOrWhiteSpace(newProfileRel) ? DEFAULT_AVATAR_REL : newProfileRel;
                ApplyAvatarFromRelative(_profilePath);

                _orig = new UserSnapshot
                {
                    Email = newEmail,
                    Phone = newPhone,
                    First = newFirst,
                    Last = newLast,
                    ProfilePath = _profilePath
                };

                _pendingProfile = null;
                SetEditMode(false);
                MessageBox.Show("บันทึกเรียบร้อย", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                // กันรอบสุดท้ายกรณีมี UNIQUE ที่ DB (ผิดพลาดพร้อมกันหลายช่อง)
                MessageBox.Show("ข้อมูลซ้ำกับในระบบ (อีเมล/เบอร์โทร)", "แจ้งเตือน",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("บันทึกไม่สำเร็จ: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmDiscardIfNeeded()) return;
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!ConfirmDiscardIfNeeded()) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        private bool ConfirmDiscardIfNeeded()
        {
            if (_editMode)
            {
                var r = MessageBox.Show("ยังไม่ได้บันทึก ต้องการละทิ้งการแก้ไขไหม?",
                                        "ยืนยัน", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r == MessageBoxResult.No) return false;

                CancelBtn_Click(this, new RoutedEventArgs());
            }
            return true;
        }

        private void BtnChangePhoto_Click(object sender, RoutedEventArgs e)
        {
            if (!_editMode)
            {
                MessageBox.Show("กด 'แก้ไขข้อมูล' ก่อนถึงจะเปลี่ยนรูปได้", "แจ้งเตือน",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new OpenFileDialog
            {
                Title = "เลือกไฟล์รูปโปรไฟล์",
                Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
                Multiselect = false
            };
            if (dlg.ShowDialog() != true) return;

            _pendingProfile = dlg.FileName;           // พรีวิวเท่านั้น
            ApplyAvatarFromAbsolute(_pendingProfile);
        }

        // ===== Validators แบบบ้าน ๆ =====
        private static bool IsValidEmail(string e)
        {
            if (string.IsNullOrWhiteSpace(e)) return false;
            return Regex.IsMatch(e, @"^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$");
        }

        private static bool IsValidPhone(string ph)
        {
            if (string.IsNullOrWhiteSpace(ph)) return false;
            return Regex.IsMatch(ph, @"^0\d{9}$");
        }
    }
}

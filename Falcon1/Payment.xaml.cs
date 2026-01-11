using Microsoft.Win32;
using MySql.Data.MySqlClient;
using System;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Reflection;
using System.Windows;
using Falcon1.Services;

namespace Falcon1
{
    public partial class Payment : Window, INotifyPropertyChanged
    {
        private readonly string connStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        private string _qrImagePath = "";
        public string QrImagePath
        {
            get => _qrImagePath;
            set { _qrImagePath = value; OnPropertyChanged(nameof(QrImagePath)); OnPropertyChanged(nameof(IsQrMissing)); }
        }
        public bool IsQrMissing => string.IsNullOrWhiteSpace(_qrImagePath) || !File.Exists(_qrImagePath);

        private string? _slipPath;
        public string? SlipPath
        {
            get => _slipPath;
            set { _slipPath = value; OnPropertyChanged(nameof(SlipPath)); }
        }

        private string _customerName = "";
        public string CustomerName
        {
            get => _customerName;
            set { _customerName = value; OnPropertyChanged(nameof(CustomerName)); }
        }

        private int _totalQuantity;
        public int TotalQuantity
        {
            get => _totalQuantity;
            set { _totalQuantity = value; OnPropertyChanged(nameof(TotalQuantity)); }
        }

        private decimal _subtotal;
        public decimal Subtotal
        {
            get => _subtotal;
            set { _subtotal = value; OnPropertyChanged(nameof(Subtotal)); }
        }

        public DateTime OrderDate { get; set; } = DateTime.Now;

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public Payment()
        {
            InitializeComponent();
            DataContext = this;

            if (!CurrentUser.IsLoggedIn)
            {
                MessageBox.Show("กรุณาเข้าสู่ระบบก่อนเข้าหน้าชำระเงิน", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }

            CustomerName = ResolveCustomerName();
            RefreshCartNumbers();
            QrImagePath = FindQrPath();
        }

        private void RefreshCartNumbers()
        {
            TotalQuantity = CartService.Instance.TotalQuantity;
            Subtotal = CartService.Instance.Subtotal;
        }

        private string ResolveCustomerName()
        {
            try
            {
                var fullNameProp = typeof(CurrentUser).GetProperty("FullName", BindingFlags.Public | BindingFlags.Static);
                var full = fullNameProp?.GetValue(null) as string;
                if (!string.IsNullOrWhiteSpace(full)) return full.Trim();
            }
            catch { }

            try
            {
                if (CurrentUser.Id > 0)
                {
                    using var conn = new MySqlConnection(connStr);
                    conn.Open();
                    using var cmd = new MySqlCommand(
                        "SELECT first_name, last_name FROM users WHERE id=@id LIMIT 1", conn);
                    cmd.Parameters.AddWithValue("@id", CurrentUser.Id);
                    using var rd = cmd.ExecuteReader(CommandBehavior.SingleRow);
                    if (rd.Read())
                    {
                        string f = rd.IsDBNull(0) ? "" : rd.GetString(0);
                        string l = rd.IsDBNull(1) ? "" : rd.GetString(1);
                        string full = (f + " " + l).Trim();
                        if (!string.IsNullOrWhiteSpace(full)) return full;
                    }
                }
            }
            catch { }

            return CurrentUser.Username ?? "";
        }

        private string FindQrPath()
        {
            string[] candidates = {
                "images\\qr.png","images\\qr.jpg","images\\qr.jpeg",
                "image\\qr.png","image\\qr.jpg","image\\qr.jpeg"
            };

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var rel in candidates)
            {
                var p = Path.Combine(baseDir, rel);
                if (File.Exists(p)) return p;
            }

            var dir = new DirectoryInfo(baseDir);
            for (int up = 0; up < 4 && dir != null; up++, dir = dir.Parent)
            {
                foreach (var rel in candidates)
                {
                    var p = Path.Combine(dir.FullName, rel);
                    if (File.Exists(p)) return p;
                }
            }
            return "";
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void UploadSlip_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new OpenFileDialog
                {
                    Title = "เลือกไฟล์สลิป (รูปภาพ)",
                    Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.gif"
                };
                if (dlg.ShowDialog() == true)
                {
                    SlipPath = dlg.FileName;
                    MessageBox.Show("แนบสลิปเรียบร้อย ✅", "สำเร็จ",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("เลือกไฟล์ไม่สำเร็จ: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void Confirm_Click(object sender, RoutedEventArgs e)
        {
            // ✅ เช็กตรงนี้แทน (binding ไม่ต้อง)
            if (string.IsNullOrWhiteSpace(SlipPath) || !File.Exists(SlipPath))
            {
                MessageBox.Show("กรุณาแนบไฟล์สลิปก่อนยืนยันการชำระเงิน", "ต้องแนบสลิป",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (CartService.Instance.Items.Count == 0)
            {
                MessageBox.Show("ไม่มีสินค้าในตะกร้า", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                int orderId = await OrderService.SaveOrder(CurrentUser.Id, CurrentUser.Username);
                await OrderService.UpdateSlipPathAsync(orderId, SlipPath!, markPaid: false);

                MessageBox.Show($"ส่งสลิปเรียบร้อย #{orderId}\nรอแอดมินตรวจยืนยันการชำระเงิน",
                    "Submitted", MessageBoxButton.OK, MessageBoxImage.Information);

                CartService.Instance.Clear();
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("ทำรายการไม่สำเร็จ: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}

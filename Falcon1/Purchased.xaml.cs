using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using MySql.Data.MySqlClient;
using Falcon1.Services; // ReceiptService

namespace Falcon1
{
    public partial class Purchased : Window
    {
        private readonly CultureInfo _th = new("th-TH");

        private const string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        private readonly List<OrderView> _orders = new();

        public Purchased()
        {
            InitializeComponent();
            Loaded += async (_, __) => await LoadOrdersAsync();
        }

        private static int Ord(MySqlDataReader r, string name) => r.GetOrdinal(name);
        private static int Int(MySqlDataReader r, string name)
            => r.IsDBNull(Ord(r, name)) ? 0 : r.GetInt32(Ord(r, name));
        private static decimal Dec(MySqlDataReader r, string name)
            => r.IsDBNull(Ord(r, name)) ? 0m : r.GetDecimal(Ord(r, name));
        private static string Str(MySqlDataReader r, string name)
            => r.IsDBNull(Ord(r, name)) ? string.Empty : r.GetString(Ord(r, name));
        private static DateTime Dt(MySqlDataReader r, string name)
            => r.IsDBNull(Ord(r, name)) ? DateTime.MinValue : r.GetDateTime(Ord(r, name));

        private void Back_Click(object sender, RoutedEventArgs e) => Close();

        private void Receipt_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not OrderView ov) return;

            var st = (ov.Status ?? "").Trim().ToUpperInvariant();
            if (st != "PAID")
            {
                MessageBox.Show(this,
                    "ดูใบเสร็จได้เฉพาะคำสั่งซื้อที่ชำระเงินสำเร็จ (PAID) เท่านั้น",
                    "ไม่สามารถเปิดใบเสร็จ",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                string pdf = ReceiptService.GenerateReceiptFromDb(ov.Id);
                ReceiptService.Open(pdf);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "สร้างใบเสร็จไม่สำเร็จ",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Detail_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not OrderView ov) return;

            var st = (ov.Status ?? "").Trim().ToUpperInvariant();
            if (st == "REJECTED")
            {
                MessageBox.Show(this,
                    "เนื่องจากทางเราตรวจพบความผิดปกติในด้านการทำธุรกรรมของท่าน \n" +
                    "จึงขอระงับการซื้อขายสินค้าดังกล่าว และทำการคืนเงินให้ท่าน \n" +
                    "( 555 บิดแล้วรวย ซวยแล้วน้อง)",
                    "การสั่งซื้อของท่านถูกปฏิเสธ",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var lines = ov.Items.Select(i =>
                $"• {i.Name}  x{i.Quantity}  = {i.LineTotal.ToString("N2", _th)} ฿");
            string body = string.Join("\n", lines);

            MessageBox.Show(this,
                $"เลขที่คำสั่งซื้อ: #{ov.Id}\n" +
                $"วันที่: {ov.CreatedAt:dd/MM/yyyy HH:mm}\n" +
                $"สถานะ: {ov.Status}\n" +
                $"ยอดรวม: {ov.Subtotal.ToString("N2", _th)} ฿\n\n" +
                $"สินค้า\n{body}",
                "รายละเอียดออเดอร์",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async Task LoadOrdersAsync()
        {
            _orders.Clear();

            if (!CurrentUser.IsLoggedIn)
            {
                EmptyPanel.Visibility = Visibility.Visible;
                OrderList.ItemsSource = null;
                return;
            }

            try
            {
                using var conn = new MySqlConnection(ConnStr);
                await conn.OpenAsync();

                var tmp = new List<OrderView>();
                using (var cmd = new MySqlCommand(@"
SELECT id, status, total_quantity, subtotal, created_at
FROM orders
WHERE user_id = @uid
ORDER BY created_at DESC;", conn))
                {
                    cmd.Parameters.AddWithValue("@uid", CurrentUser.Id);
                    using var rdr = (MySqlDataReader)await cmd.ExecuteReaderAsync();
                    while (await rdr.ReadAsync())
                    {
                        var status = Str(rdr, "status").Trim().ToUpperInvariant();
                        tmp.Add(new OrderView
                        {
                            Id = Int(rdr, "id"),
                            Status = status,
                            TotalQuantity = Int(rdr, "total_quantity"),
                            Subtotal = Dec(rdr, "subtotal"),
                            CreatedAt = Dt(rdr, "created_at"),
                            Items = new List<OrderLineView>()
                        });
                    }
                }

                if (tmp.Count == 0)
                {
                    EmptyPanel.Visibility = Visibility.Visible;
                    OrderList.ItemsSource = null;
                    return;
                }

                using (var cmd = new MySqlCommand(@"
SELECT order_id, name, category, subcategory, price, quantity, line_total, image_path
FROM order_items
WHERE order_id = @oid
ORDER BY id;", conn))
                {
                    cmd.Parameters.Add("@oid", MySqlDbType.Int32);

                    foreach (var ov in tmp)
                    {
                        ov.Items.Clear();
                        cmd.Parameters["@oid"].Value = ov.Id;
                        using var rdr = (MySqlDataReader)await cmd.ExecuteReaderAsync();
                        while (await rdr.ReadAsync())
                        {
                            ov.Items.Add(new OrderLineView
                            {
                                Name = rdr.IsDBNull(1) ? "" : rdr.GetString(1),
                                Category = rdr.IsDBNull(2) ? "" : rdr.GetString(2),
                                SubCategory = rdr.IsDBNull(3) ? "" : rdr.GetString(3),
                                Price = rdr.IsDBNull(4) ? 0 : rdr.GetDecimal(4),
                                Quantity = rdr.IsDBNull(5) ? 0 : rdr.GetInt32(5),
                                LineTotal = rdr.IsDBNull(6) ? 0 : rdr.GetDecimal(6),
                                ImagePath = rdr.IsDBNull(7) ? null : rdr.GetString(7)
                            });
                        }
                    }
                }

                _orders.AddRange(tmp);
                OrderList.ItemsSource = _orders;
                EmptyPanel.Visibility = _orders.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            catch (Exception ex)
            {
                EmptyPanel.Visibility = Visibility.Visible;
                OrderList.ItemsSource = null;
                MessageBox.Show(this, ex.Message, "โหลดประวัติการสั่งซื้อล้มเหลว",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public sealed class OrderView
    {
        public int Id { get; set; }
        public string Status { get; set; } = "PLACED";
        public int TotalQuantity { get; set; }
        public decimal Subtotal { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<OrderLineView> Items { get; set; } = new();
    }

    public sealed class OrderLineView
    {
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string SubCategory { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public int Quantity { get; set; }
        public decimal LineTotal { get; set; }
        public string? ImagePath { get; set; }
    }
}

using MySql.Data.MySqlClient;
using System;
using System.Data;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Falcon1.Adcont
{
    public partial class OrderItemsDialog : Window
    {
        private readonly int _orderId;
        private readonly string _connStr;
        private static readonly CultureInfo TH = new CultureInfo("th-TH");

        public OrderItemsDialog(int orderId, string connStr)
        {
            InitializeComponent();
            _orderId = orderId;
            _connStr = connStr;
            Loaded += OrderItemsDialog_Loaded;
        }

        private async void OrderItemsDialog_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadAsync();
        }

        private Task<DataTable> ExecTableAsync(string sql, params MySqlParameter[] ps)
        {
            return Task.Run(() =>
            {
                var dt = new DataTable();
                try
                {
                    using var conn = new MySqlConnection(_connStr);
                    conn.Open();
                    using var cmd = new MySqlCommand(sql, conn);
                    if (ps != null)
                        foreach (var p in ps) cmd.Parameters.Add(p);
                    using var da = new MySqlDataAdapter(cmd);
                    da.Fill(dt);
                }
                catch (Exception ex)
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                        MessageBox.Show("โหลดข้อมูลล้มเหลว: " + ex.Message,
                            "Error", MessageBoxButton.OK, MessageBoxImage.Error));
                }
                return dt;
            });
        }

        private async Task LoadAsync()
        {
            // ---------- Header ----------
            var hdrSql = @"SELECT o.id, o.username, o.created_at, o.status
                           FROM orders o WHERE o.id=@id LIMIT 1;";
            var hdr = await ExecTableAsync(hdrSql, new MySqlParameter("@id", _orderId));

            string username = "—", status = "—";
            DateTime? created = null;

            if (hdr.Rows.Count > 0)
            {
                var r = hdr.Rows[0];
                username = r["username"]?.ToString() ?? "—";
                status = r["status"]?.ToString() ?? "—";
                if (DateTime.TryParse(r["created_at"]?.ToString(), out var dt)) created = dt;
            }

            TitleText.Text = $"คำสั่งซื้อ #{_orderId}";
            SubText.Text = $"ลูกค้า: {username}    •    วันที่: {created?.ToString("dd/MM/yyyy", TH)}    •    สถานะ: {status}";

            // ---------- Items ----------
            var itemSql = @"
SELECT
  oi.name        AS Name,
  COALESCE(oi.subcategory,'—') AS Subcategory,
  COALESCE(oi.category,'—')    AS Category,
  oi.price       AS Price,
  oi.quantity    AS Qty,
  oi.line_total  AS LineTotal
FROM order_items oi
WHERE oi.order_id=@id
ORDER BY oi.id;";
            var items = await ExecTableAsync(itemSql, new MySqlParameter("@id", _orderId));

            ItemsHost.Children.Clear();

            decimal total = 0m;
            int totalQty = 0;

            foreach (DataRow r in items.Rows)
            {
                string name = r["Name"]?.ToString() ?? "—";
                string cat = r["Category"]?.ToString() ?? "—";
                string subcat = r["Subcategory"]?.ToString() ?? "—";
                decimal price = r["Price"] == DBNull.Value ? 0m : Convert.ToDecimal(r["Price"]);
                int qty = r["Qty"] == DBNull.Value ? 0 : Convert.ToInt32(r["Qty"]);
                decimal line = r["LineTotal"] == DBNull.Value ? price * qty : Convert.ToDecimal(r["LineTotal"]);

                total += line;
                totalQty += qty;

                // ----------- Layout 1 รายการ -----------
                var itemPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };

                // ชื่อสินค้า (พาดหัว)
                var nameText = new TextBlock
                {
                    Text = name,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39))
                };
                itemPanel.Children.Add(nameText);

                // หมวดหมู่ / ประเภทย่อย
                var catText = new TextBlock
                {
                    Text = $"หมวดหมู่: {cat}   •   ประเภทย่อย: {subcat}",
                    Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)),
                    FontSize = 12,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                itemPanel.Children.Add(catText);

                // ราคา × จำนวน = ยอดรวม  (฿ อยู่หลัง)
                var priceText = new TextBlock
                {
                    Text = $"{price.ToString("N2", TH)}฿ × {qty}  =  {line.ToString("N2", TH)}฿",
                    FontWeight = FontWeights.Medium,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.FromRgb(31, 41, 55)),
                    Margin = new Thickness(0, 4, 0, 0)
                };
                itemPanel.Children.Add(priceText);

                // เส้นคั่น
                var lineRect = new Rectangle
                {
                    Height = 1,
                    Fill = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                    Margin = new Thickness(0, 8, 0, 8)
                };
                itemPanel.Children.Add(lineRect);

                ItemsHost.Children.Add(itemPanel);
            }

            // ---------- Summary ----------
            SummaryLeft.Text = $"ทั้งหมด {items.Rows.Count} รายการ, รวม {totalQty} ชิ้น";
            SummaryRight.Text = $"รวมทั้งสิ้น: {total.ToString("N2", TH)}฿";
        }
    }
}

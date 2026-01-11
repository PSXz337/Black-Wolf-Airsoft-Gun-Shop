using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Falcon1.Controls
{
    public partial class HomeControl : UserControl, Falcon1.ISearchConsumer
    {
        private const string ConnStr = "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";
        private const string PlaceholderRel = "Assets/placeholder.png";

        private readonly List<ProductItem> _all = new();   // เก็บเฉพาะสินค้าที่ stock > 0
        private readonly List<ProductItem> _view = new();  // ชุดที่แสดงผล (สูงสุด 8 ชิ้น)
        private readonly CartService _cart = CartService.Instance;

        private string _lastQuery = string.Empty;

        public HomeControl()
        {
            InitializeComponent();

            // โหลดข้อมูลแบบไม่บล็อก UI
            Loaded += async (_, __) =>
            {
                try
                {
                    await Task.Run(LoadProducts);
                    ApplyFilterAndShow();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("เกิดข้อผิดพลาดในการโหลดสินค้า: " + ex.Message,
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };
        }

        // ===== รับคำค้นจาก Shell =====
        public void OnSearch(string query)
        {
            _lastQuery = (query ?? string.Empty).Trim();
            ApplyFilterAndShow();
        }

        // ===== ดึงข้อมูลจาก DB (เฉพาะ stock > 0) =====
        private void LoadProducts()
        {
            var list = new List<ProductItem>();

            using var conn = new MySql.Data.MySqlClient.MySqlConnection(ConnStr);
            conn.Open();

            // ดึงเฉพาะสินค้าที่สต็อกยังมี (stock > 0) เรียงใหม่ล่าสุดก่อน
            const string sql = @"
SELECT id,name,category,subcategory,price,stock,main_image_path,created_at
FROM products
WHERE stock > 0
ORDER BY created_at DESC
LIMIT 24;"; // เผื่อไว้สำหรับค้น/กรอง แล้วค่อยตัดเหลือ 8 ตอนแสดง

            using var cmd = new MySql.Data.MySqlClient.MySqlCommand(sql, conn);
            using var rd = cmd.ExecuteReader();

            int oId = rd.GetOrdinal("id");
            int oName = rd.GetOrdinal("name");
            int oCat = rd.GetOrdinal("category");
            int oSub = rd.GetOrdinal("subcategory");
            int oPrice = rd.GetOrdinal("price");
            int oStock = rd.GetOrdinal("stock");
            int oImg = rd.GetOrdinal("main_image_path");
            int oCreated = rd.GetOrdinal("created_at");

            while (rd.Read())
            {
                var it = new ProductItem
                {
                    Id = !rd.IsDBNull(oId) ? rd.GetInt32(oId) : 0,
                    Name = !rd.IsDBNull(oName) ? rd.GetString(oName) : "",
                    Category = !rd.IsDBNull(oCat) ? rd.GetString(oCat) : "",
                    SubCategory = !rd.IsDBNull(oSub) ? rd.GetString(oSub) : "",
                    Price = !rd.IsDBNull(oPrice) ? rd.GetDecimal(oPrice) : 0m,
                    Stock = !rd.IsDBNull(oStock) ? rd.GetInt32(oStock) : 0,
                    MainImagePath = EnsureImageOrPlaceholder(!rd.IsDBNull(oImg) ? rd.GetString(oImg) : ""),
                    CreatedAt = !rd.IsDBNull(oCreated) ? rd.GetDateTime(oCreated) : DateTime.MinValue
                };

                // ถ้า path รูปหาย ลองหารูปแรกในโฟลเดอร์ Images/{id} (งด .webp)
                if (string.IsNullOrWhiteSpace(it.MainImagePath) || !File.Exists(MakeAbs(it.MainImagePath)))
                {
                    string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", it.Id.ToString());
                    if (Directory.Exists(folder))
                    {
                        string? first = Directory.EnumerateFiles(folder)
                            .FirstOrDefault(f =>
                                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase));
                        if (!string.IsNullOrEmpty(first))
                            it.MainImagePath = first;
                    }
                }

                // กันพลาด: ถ้า stock หลุดมาเป็น 0 อีก ก็ไม่รับเข้า list
                if (it.Stock > 0)
                    list.Add(it);
            }

            // กลับมาเซ็ตบน UI thread
            Dispatcher.Invoke(() =>
            {
                _all.Clear();
                _all.AddRange(list);
            });
        }

        private static string MakeAbs(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return "";
            return Path.IsPathRooted(p)
                ? p
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, p.TrimStart('\\', '/'));
        }

        private string EnsureImageOrPlaceholder(string? dbPath)
        {
            var abs = MakeAbs(dbPath);
            if (File.Exists(abs)) return abs;

            var ph = MakeAbs(PlaceholderRel);
            return File.Exists(ph) ? ph : ""; // ส่ง "" เพื่อให้ขั้นตอนหารูปในโฟลเดอร์ทำงานต่อ
        }

        // ===== ฟิลเตอร์ + แสดงผล (สูงสุด 8 ชิ้น และต้อง stock > 0 เท่านั้น) =====
        private void ApplyFilterAndShow()
        {
            IEnumerable<ProductItem> data = _all.Where(p => p.Stock > 0);

            var q = _lastQuery;
            if (!string.IsNullOrEmpty(q))
            {
                data = data.Where(p =>
                       (p.Name?.IndexOf(q, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                    || (p.Category?.IndexOf(q, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                    || (p.SubCategory?.IndexOf(q, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0);
            }

            // ใหม่สุดก่อน และ "เอาแค่ 8 รายการ"
            data = data.OrderByDescending(p => p.CreatedAt).Take(8);

            _view.Clear();
            _view.AddRange(data);

            ProductsRepeaterHome.ItemsSource = _view;
        }

        // ===== Event จากการ์ด =====
        private void ProductCard_AddToCartRequested(object? sender, ProductItemEventArgs e)
        {
            _cart.Add(e.Item, 1);
            MessageBox.Show($"เพิ่มลงตะกร้า: {e.Item.Name}", "Cart",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}

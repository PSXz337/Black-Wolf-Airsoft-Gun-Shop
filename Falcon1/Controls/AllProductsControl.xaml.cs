using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Falcon1.Controls
{
    public partial class AllProductsControl : UserControl
    {
        // ===== CONFIG / CONST =====
        private const string ConnStr = "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";
        private const string PlaceholderRel = "Assets/placeholder.png";

        // ===== RUNTIME STATE =====
        private readonly CartService _cart = CartService.Instance;

        private int _page = 1;
        private readonly int _pageSize = 20;   // แถวละ 4 × 5 แถว
        private int _totalCount = 0;
        private int _totalPages = 1;

        private CancellationTokenSource? _cts;

        private string _q = "";
        private string _sort = "created_desc"; // created_desc | price_asc | price_desc

        // ตัวกรองหมวด / ย่อย
        private string _category = "ทั้งหมด";
        private string _subcat = "ทั้งหมด";

        // cache ไว้ จะได้ไม่ต้องหา ScrollViewer ทุกครั้ง
        private ScrollViewer? _cachedScroller;

        // item สำหรับเพจเจอร์
        private sealed class PageItem
        {
            public int Number { get; set; }
            public bool IsCurrent { get; set; }
        }

        // แม็พหมวด → ย่อย
        private static readonly Dictionary<string, List<string>> _catMap =
            new Dictionary<string, List<string>>
        {
            { "Airsoft",   new List<string> { "AEG (Automatic Electric Gun)", "GBB (Gas Blow Back)", "Sniper / DMR", "Pistol (Airsoft)" } },
            { "BBs & Fuel",new List<string> { "Airsoft BBs", "Green Gas / Propane", "CO2 Cartridges" } },
            { "Accessories", new List<string> { "Magazine", "Batteries", "Optics ", "Suppressor Muzzle", "External Parts" } },
        };

        public AllProductsControl()
        {
            InitializeComponent();

            Loaded += async (_, __) =>
            {
                InitCategories();
                await LoadPageAsync();
                // หลังโหลดแรก จับ ScrollViewer ไว้เลย
                _cachedScroller ??= FindScrollViewer(this);
            };

            Unloaded += (_, __) =>
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = null;
            };
        }

        // ====== API ให้หน้าแม่เรียก (ถ้าจะส่ง query ภายนอก) ======
        public void OnExternalQuery(string query)
        {
            _q = query ?? "";
            _page = 1;
            _ = LoadPageAsync();
        }

        public void CancelPending() => _cts?.Cancel();

        // ====== Category / Subcategory ======
        private void InitCategories()
        {
            var cats = new List<string> { "ทั้งหมด" };
            cats.AddRange(_catMap.Keys);
            CategoryBox.ItemsSource = cats;
            CategoryBox.SelectedIndex = 0;

            SubCategoryBox.ItemsSource = new List<string> { "ทั้งหมด" };
            SubCategoryBox.SelectedIndex = 0;
        }

        private void ReloadSubcategories(string category)
        {
            if (string.Equals(category, "ทั้งหมด", StringComparison.OrdinalIgnoreCase))
            {
                SubCategoryBox.ItemsSource = new List<string> { "ทั้งหมด" };
                SubCategoryBox.SelectedIndex = 0;
                return;
            }

            if (_catMap.TryGetValue(category, out var subs))
            {
                var items = new List<string> { "ทั้งหมด" };
                items.AddRange(subs);
                SubCategoryBox.ItemsSource = items;
                SubCategoryBox.SelectedIndex = 0;
            }
            else
            {
                SubCategoryBox.ItemsSource = new List<string> { "ทั้งหมด" };
                SubCategoryBox.SelectedIndex = 0;
            }
        }

        // ====== UI Events ======
        private async void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SortBox.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
            {
                _sort = tag;
                _page = 1;
                await LoadPageAsync();
                ScrollToTop();
            }
        }

        private async void CategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _category = CategoryBox.SelectedItem?.ToString() ?? "ทั้งหมด";
            ReloadSubcategories(_category);
            _page = 1;
            await LoadPageAsync();
            ScrollToTop();
        }

        private async void SubCategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _subcat = SubCategoryBox.SelectedItem?.ToString() ?? "ทั้งหมด";
            _page = 1;
            await LoadPageAsync();
            ScrollToTop();
        }

        private async void PrevBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_page > 1)
            {
                _page--;
                await LoadPageAsync();
                ScrollToTop();
            }
        }

        private async void NextBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_page < _totalPages)
            {
                _page++;
                await LoadPageAsync();
                ScrollToTop();
            }
        }

        private async void PageNumber_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PageItem pi && _page != pi.Number)
            {
                _page = pi.Number;
                await LoadPageAsync();
                ScrollToTop();
            }
        }

        private void ProductCard_AddToCartRequested(object? sender, ProductItemEventArgs e)
        {
            _cart.Add(e.Item, 1);
            MessageBox.Show($"เพิ่มลงตะกร้า: {e.Item.Name}", "Cart",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ====== Core Loader ======
        private async Task LoadPageAsync()
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            try
            {
                SetLoading(true);

                _totalCount = await Task.Run(() => QueryProductsCount(_q), token);
                _totalPages = Math.Max(1, (int)Math.Ceiling(_totalCount / (double)_pageSize));
                if (_page > _totalPages) _page = _totalPages;

                var realItems = await Task.Run(() => QueryProductsPage(_page, _pageSize, _q, _sort), token);
                if (token.IsCancellationRequested) return;

                ProductsRepeaterAll.ItemsSource = realItems;

                RefreshPager();
            }
            catch (OperationCanceledException) { /* ignore */ }
            catch (Exception ex)
            {
                MessageBox.Show("โหลดข้อมูลล้มเหลว: " + ex.Message, "All Products",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetLoading(false);
            }
        }

        private void RefreshPager()
        {
            const int window = 5;
            int half = window / 2;

            int start = Math.Max(1, _page - half);
            int end = Math.Min(_totalPages, start + window - 1);
            start = Math.Max(1, end - window + 1);

            var items = new List<PageItem>();
            for (int i = start; i <= end; i++)
                items.Add(new PageItem { Number = i, IsCurrent = (i == _page) });

            PagerNumbers.ItemsSource = items;

            // ป้องกัน NullReference ตอน UI ยังไม่ materialize
            if (PrevBtn != null) PrevBtn.IsEnabled = _page > 1;
            if (NextBtn != null) NextBtn.IsEnabled = _page < _totalPages;
        }

        private void SetLoading(bool isLoading)
        {
            if (LoadingOverlay != null)
                LoadingOverlay.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;

            this.Cursor = isLoading ? System.Windows.Input.Cursors.Wait : null;

            // ป้องกัน null (ช่วงโหลดรอบแรก field ยังไม่พร้อม)
            if (PrevBtn != null)
                PrevBtn.IsEnabled = !isLoading && _page > 1;

            if (NextBtn != null)
                NextBtn.IsEnabled = !isLoading && _page < _totalPages;
        }

        private void ScrollToTop()
        {
            // ค้นหา ScrollViewer แค่ครั้งแรก แล้ว cache
            _cachedScroller ??= FindScrollViewer(this);

            if (_cachedScroller == null) return;

            // ใช้ Dispatcher ให้เลื่อนหลังจาก layout อัปเดตแล้ว
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _cachedScroller.ScrollToVerticalOffset(0);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // ค้นหา ScrollViewer ตัวแรกใน subtree
        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            if (root == null) return null;

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer sv) return sv;
                var deep = FindScrollViewer(child);
                if (deep != null) return deep;
            }
            return null;
        }

        // ====== DB ======
        private int QueryProductsCount(string q)
        {
            using var conn = new MySql.Data.MySqlClient.MySqlConnection(ConnStr);
            conn.Open();

            string sql = @"
SELECT COUNT(*)
FROM products
WHERE
    (@q = '' OR name LIKE CONCAT('%', @q, '%')
              OR category LIKE CONCAT('%', @q, '%')
              OR subcategory LIKE CONCAT('%', @q, '%'))
AND (@cat = 'ทั้งหมด' OR TRIM(category) = TRIM(@cat))
AND (@sub = 'ทั้งหมด' OR TRIM(subcategory) = TRIM(@sub));";

            using var cmd = new MySql.Data.MySqlClient.MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@q", q ?? "");
            cmd.Parameters.AddWithValue("@cat", _category ?? "ทั้งหมด");
            cmd.Parameters.AddWithValue("@sub", _subcat ?? "ทั้งหมด");

            var obj = cmd.ExecuteScalar();
            return Convert.ToInt32(obj, CultureInfo.InvariantCulture);
        }

        private List<ProductItem> QueryProductsPage(int page, int take, string q, string sort)
        {
            var list = new List<ProductItem>();
            int skip = (page - 1) * _pageSize;

            using var conn = new MySql.Data.MySqlClient.MySqlConnection(ConnStr);
            conn.Open();

            string orderBy = sort switch
            {
                "price_asc" => "ORDER BY price ASC, id ASC",
                "price_desc" => "ORDER BY price DESC, id DESC",
                _ => "ORDER BY created_at DESC, id DESC"
            };

            string sql = $@"
SELECT id,name,category,subcategory,price,stock,main_image_path,created_at
FROM products
WHERE
    (@q = '' OR name LIKE CONCAT('%', @q, '%')
              OR category LIKE CONCAT('%', @q, '%')
              OR subcategory LIKE CONCAT('%', @q, '%'))
AND (@cat = 'ทั้งหมด' OR TRIM(category) = TRIM(@cat))
AND (@sub = 'ทั้งหมด' OR TRIM(subcategory) = TRIM(@sub))
{orderBy}
LIMIT @take OFFSET @skip;";

            using var cmd = new MySql.Data.MySqlClient.MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@q", q ?? "");
            cmd.Parameters.AddWithValue("@cat", _category ?? "ทั้งหมด");
            cmd.Parameters.AddWithValue("@sub", _subcat ?? "ทั้งหมด");
            cmd.Parameters.AddWithValue("@take", take);
            cmd.Parameters.AddWithValue("@skip", skip);

            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                var it = new ProductItem
                {
                    Id = rd.GetInt32("id"),
                    Name = rd.GetString("name"),
                    Category = rd.IsDBNull("category") ? "" : rd.GetString("category"),
                    SubCategory = rd.IsDBNull("subcategory") ? "" : rd.GetString("subcategory"),
                    Price = rd.IsDBNull("price") ? 0 : rd.GetDecimal("price"),
                    Stock = rd.IsDBNull("stock") ? 0 : rd.GetInt32("stock"),
                    MainImagePath = EnsureImageOrPlaceholder(rd.IsDBNull("main_image_path") ? "" : rd.GetString("main_image_path")),
                    CreatedAt = rd.IsDBNull("created_at") ? DateTime.MinValue : rd.GetDateTime("created_at")
                };

                list.Add(it);
            }
            return list;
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
            return File.Exists(ph) ? ph : "";
        }
    }
}

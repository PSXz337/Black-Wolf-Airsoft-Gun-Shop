using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Falcon1.Controls
{
    public partial class Search : UserControl
    {
        private const string ConnStr = "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";
        private const string PlaceholderRel = "Assets/placeholder.png";

        private readonly CartService _cart = CartService.Instance;

        private int _page = 1;
        private readonly int _pageSize = 20;
        private int _totalCount = 0;
        private int _totalPages = 1;

        private CancellationTokenSource? _cts;
        private string _query = "";

        private sealed class PageItem
        {
            public int Number { get; set; }
            public bool IsCurrent { get; set; }
        }

        public Search()
        {
            InitializeComponent();
            Unloaded += (_, __) => { _cts?.Cancel(); _cts?.Dispose(); _cts = null; };
        }

        // เรียกจาก Main เมื่อ SearchBar ยิงอีเวนต์
        public async void OnExternalQuery(string query)
        {
            _query = query ?? "";
            _page = 1;
            await LoadPageAsync();
        }

        public void CancelPending()
        {
            _cts?.Cancel();
        }

        private async Task LoadPageAsync()
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            try
            {
                SetLoading(true);

                _totalCount = await Task.Run(() => QueryProductsCount(_query), token);
                _totalPages = Math.Max(1, (int)Math.Ceiling(_totalCount / (double)_pageSize));
                if (_page > _totalPages) _page = _totalPages;

                // Header
                CountNumRun.Text = _totalCount.ToString("N0", CultureInfo.InvariantCulture);
                QueryChipText.Text = string.IsNullOrWhiteSpace(_query) ? "ทั้งหมด" : _query;

                var realItems = await Task.Run(() => QueryProductsPage(_page, _pageSize, _query), token);
                if (token.IsCancellationRequested) return;

                // เติม null ให้ครบหน้า ให้ UniformGrid เรียงสวย
                var display = new List<object?>(realItems);
                while (display.Count < _pageSize) display.Add(null);
                SearchRepeater.ItemsSource = display;

                EmptyState.Visibility = (_totalCount == 0) ? Visibility.Visible : Visibility.Collapsed;
                PagerContainer.Visibility = (_totalPages > 1) ? Visibility.Visible : Visibility.Collapsed;

                RefreshPager();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                MessageBox.Show("โหลดผลการค้นหาล้มเหลว: " + ex.Message, "Search",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetLoading(false);
            }
        }

        private void RefreshPager()
        {
            int window = 5;
            int half = window / 2;

            int start = Math.Max(1, _page - half);
            int end = Math.Min(_totalPages, start + window - 1);
            start = Math.Max(1, end - window + 1);

            var items = new List<PageItem>();
            for (int i = start; i <= end; i++)
                items.Add(new PageItem { Number = i, IsCurrent = (i == _page) });

            PagerNumbers.ItemsSource = items;
            PrevBtn.IsEnabled = _page > 1;
            NextBtn.IsEnabled = _page < _totalPages;
        }

        private void PrevBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_page > 1)
            {
                _page--;
                _ = LoadPageAsync();
            }
        }

        private void NextBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_page < _totalPages)
            {
                _page++;
                _ = LoadPageAsync();
            }
        }

        private void PageNumber_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PageItem pi && _page != pi.Number)
            {
                _page = pi.Number;
                _ = LoadPageAsync();
            }
        }

        private void ProductCard_AddToCartRequested(object sender, ProductItemEventArgs e)
        {
            _cart.Add(e.Item, 1);
            MessageBox.Show($"เพิ่มลงตะกร้า: {e.Item.Name}", "Cart",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void SetLoading(bool isLoading)
        {
            LoadingOverlay.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
            this.Cursor = isLoading ? System.Windows.Input.Cursors.Wait : null;
        }

        // ===== DB =====
        private int QueryProductsCount(string q)
        {
            using var conn = new MySql.Data.MySqlClient.MySqlConnection(ConnStr);
            conn.Open();

            string sql = @"
SELECT COUNT(*) 
FROM products
WHERE (@q = '' OR name        LIKE CONCAT('%', @q, '%')
               OR category    LIKE CONCAT('%', @q, '%')
               OR subcategory LIKE CONCAT('%', @q, '%'))";

            using var cmd = new MySql.Data.MySqlClient.MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@q", q ?? "");
            var obj = cmd.ExecuteScalar();
            return Convert.ToInt32(obj, CultureInfo.InvariantCulture);
        }

        private List<ProductItem> QueryProductsPage(int page, int take, string q)
        {
            var list = new List<ProductItem>();
            int skip = (page - 1) * _pageSize;

            using var conn = new MySql.Data.MySqlClient.MySqlConnection(ConnStr);
            conn.Open();

            string sql = @"
SELECT id,name,category,subcategory,price,stock,main_image_path,created_at
FROM products
WHERE (@q = '' OR name        LIKE CONCAT('%', @q, '%')
               OR category    LIKE CONCAT('%', @q, '%')
               OR subcategory LIKE CONCAT('%', @q, '%'))
ORDER BY created_at DESC
LIMIT @take OFFSET @skip;";

            using var cmd = new MySql.Data.MySqlClient.MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@q", q ?? "");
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

        private string EnsureImageOrPlaceholder(string? dbPath)
        {
            var abs = MakeAbs(dbPath);
            if (File.Exists(abs)) return abs;

            var ph = MakeAbs(PlaceholderRel);
            return File.Exists(ph) ? ph : "";
        }

        private static string MakeAbs(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return "";
            return Path.IsPathRooted(p)
                ? p
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, p.TrimStart('\\', '/'));
        }
    }
}

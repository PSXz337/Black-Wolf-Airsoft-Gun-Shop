using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using MySql.Data.MySqlClient;
using Falcon1.Controls; // ProductCardControl, AddEditProductControl

namespace Falcon1
{
    public partial class Management : UserControl
    {
        private const string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";
        private const string PlaceholderRel = "Assets/placeholder.png";

        // ====== Event: แจ้งขอแก้ไขสินค้า (ให้ AdminWindow จับต่อ) ======
        public event EventHandler<ProductItemEventArgs>? EditRequested;

        // ===================== State =====================
        public ObservableCollection<ProductItem> Items { get; } = new();

        private CancellationTokenSource? _cts;
        private bool _isLoading = false;

        // เพจจิ้ง: ตั้ง pageSize ให้เหมาะกับเลย์เอาต์ (WrapPanel การ์ดกว้าง ~314)
        private int _page = 1;
        private readonly int _pageSize = 24;  // 6 แถว x 4 คอลัมน์ (โดยประมาณ)
        private int _totalCount = 0;
        private int _totalPages = 1;

        // ฟิลเตอร์
        private string _q = "";
        private string _sort = "created_desc"; // created_desc | price_asc | price_desc
        private string _category = "ทั้งหมด";
        private string _subcat = "ทั้งหมด";

        private readonly DispatcherTimer _searchTimer;

        // เพจเจอร์ item
        private sealed class PageItem
        {
            public int Number { get; set; }
            public bool IsCurrent { get; set; }
        }

        // แมพ Category → Subcategory
        private static readonly Dictionary<string, List<string>> _catMap =
            new Dictionary<string, List<string>>
            {
                { "Airsoft",    new List<string> { "AEG (Automatic Electric Gun)", "GBB (Gas Blow Back)", "Sniper / DMR", "Pistol (Airsoft)" } },
                { "BBs & Fuel", new List<string> { "Airsoft BBs", "Green Gas / Propane", "CO2 Cartridges" } },
                { "Accessories",new List<string> { "Magazine", "Batteries", "Optics ", "Suppressor Muzzle", "External Parts" } },
            };

        public Management()
        {
            InitializeComponent();

            // ผูก Items ให้ CardList
            CardList.ItemsSource = Items;

            // ดีบาวซ์ช่องค้นหา
            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _searchTimer.Tick += (_, __) =>
            {
                _searchTimer.Stop();
                _page = 1;
                _ = LoadPageAsync();
            };

            HookFilterEvents();
        }

        // ===================== Loaded =====================
        private async void Root_Loaded(object sender, RoutedEventArgs e)
        {
            InitCategories();
            await LoadPageAsync();
        }

        // ===================== Filters init / events =====================
        private void InitCategories()
        {
            try
            {
                if (CategoryBoxM != null)
                {
                    var cats = new List<string> { "ทั้งหมด" };
                    foreach (var k in _catMap.Keys) cats.Add(k);
                    CategoryBoxM.ItemsSource = cats;
                    CategoryBoxM.SelectedIndex = 0;
                }

                if (SubCategoryBoxM != null)
                {
                    SubCategoryBoxM.ItemsSource = new List<string> { "ทั้งหมด" };
                    SubCategoryBoxM.SelectedIndex = 0;
                }
            }
            catch
            {
                // เงียบไว้ ไม่ให้ลาม
            }
        }

        private void ReloadSubcategories(string category)
        {
            if (SubCategoryBoxM == null) return;

            if (string.Equals(category, "ทั้งหมด", StringComparison.OrdinalIgnoreCase))
            {
                SubCategoryBoxM.ItemsSource = new List<string> { "ทั้งหมด" };
                SubCategoryBoxM.SelectedIndex = 0;
                return;
            }

            if (_catMap.TryGetValue(category, out var subs))
            {
                var items = new List<string> { "ทั้งหมด" };
                items.AddRange(subs);
                SubCategoryBoxM.ItemsSource = items;
                SubCategoryBoxM.SelectedIndex = 0;
            }
            else
            {
                SubCategoryBoxM.ItemsSource = new List<string> { "ทั้งหมด" };
                SubCategoryBoxM.SelectedIndex = 0;
            }
        }

        private void HookFilterEvents()
        {
            if (SortBoxM != null)
                SortBoxM.SelectionChanged += SortBoxM_SelectionChanged;

            if (SearchBoxM != null)
            {
                SearchBoxM.TextChanged += SearchBoxM_TextChanged;
                SearchBoxM.KeyDown += SearchBoxM_KeyDown;
            }

            if (CategoryBoxM != null)
                CategoryBoxM.SelectionChanged += CategoryBoxM_SelectionChanged;

            if (SubCategoryBoxM != null)
                SubCategoryBoxM.SelectionChanged += SubCategoryBoxM_SelectionChanged;

            if (PrevBtnM != null) PrevBtnM.Click += PrevBtnM_Click;
            if (NextBtnM != null) NextBtnM.Click += NextBtnM_Click;
        }

        private void SortBoxM_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SortBoxM?.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tagStr && !string.IsNullOrWhiteSpace(tagStr))
            {
                _sort = tagStr;
                _page = 1;
                _ = LoadPageAsync();
            }
        }

        private void SearchBoxM_TextChanged(object sender, TextChangedEventArgs e)
        {
            _q = (SearchBoxM?.Text ?? string.Empty).Trim();
            _searchTimer.Stop();
            _searchTimer.Start();
        }

        private void SearchBoxM_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                _searchTimer.Stop();
                _page = 1;
                _ = LoadPageAsync();
                e.Handled = true;
            }
        }

        private void CategoryBoxM_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _category = CategoryBoxM?.SelectedItem?.ToString() ?? "ทั้งหมด";
            ReloadSubcategories(_category);
            _page = 1;
            _ = LoadPageAsync();
        }

        private void SubCategoryBoxM_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _subcat = SubCategoryBoxM?.SelectedItem?.ToString() ?? "ทั้งหมด";
            _page = 1;
            _ = LoadPageAsync();
        }

        private void PrevBtnM_Click(object sender, RoutedEventArgs e)
        {
            if (_page > 1)
            {
                _page--;
                _ = LoadPageAsync();
            }
        }

        private void NextBtnM_Click(object sender, RoutedEventArgs e)
        {
            if (_page < _totalPages)
            {
                _page++;
                _ = LoadPageAsync();
            }
        }

        private void PagerNumber_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PageItem pi)
            {
                if (_page != pi.Number)
                {
                    _page = pi.Number;
                    _ = LoadPageAsync();
                }
            }
        }

        // ===================== Core Loader =====================
        public async Task LoadPageAsync()
        {
            if (_isLoading) return;

            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            try
            {
                _isLoading = true;
                SetLoading(true);
                Items.Clear();

                // นับทั้งหมด
                _totalCount = await Task.Run(() => QueryProductsCount(_q), token);
                _totalPages = Math.Max(1, (int)Math.Ceiling(_totalCount / (double)_pageSize));
                if (_page > _totalPages) _page = _totalPages;

                // ดึงหน้า
                var realItems = await Task.Run(() => QueryProductsPage(_page, _pageSize, _q, _sort), token);
                if (token.IsCancellationRequested) return;

                foreach (var it in realItems) Items.Add(it);

                // สรุปผล
                if (ResultSummary != null)
                {
                    ResultSummary.Text = (string.IsNullOrEmpty(_q) && _category == "ทั้งหมด" && _subcat == "ทั้งหมด")
                        ? $"พบสินค้า {_totalCount} รายการ"
                        : $"พบสินค้า {_totalCount} รายการ   สำหรับคำค้นหา “{_q}”   หมวด: {_category}   ย่อย: {_subcat}";
                }

                RefreshPager();

                // เลื่อนขึ้นบนสุดทุกครั้งหลังเปลี่ยนหน้า
                ScrollHostToTop();
            }
            catch (OperationCanceledException)
            {
                // เงียบ
            }
            catch (Exception ex)
            {
                MessageBox.Show("โหลดรายการไม่สำเร็จ:\n" + ex.Message,
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetLoading(false);
                _isLoading = false;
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

            if (PagerNumbersM != null)
            {
                PagerNumbersM.ItemsSource = null;
                PagerNumbersM.ItemTemplate = BuildPagerItemTemplate();
                PagerNumbersM.ItemsSource = items;
            }

            if (PrevBtnM != null) PrevBtnM.IsEnabled = _page > 1;
            if (NextBtnM != null) NextBtnM.IsEnabled = _page < _totalPages;
        }

        private DataTemplate BuildPagerItemTemplate()
        {
            var btn = new FrameworkElementFactory(typeof(Button));
            btn.SetValue(Button.PaddingProperty, new Thickness(6, 2, 6, 2));
            btn.SetValue(Button.MarginProperty, new Thickness(6, 0, 6, 0));
            btn.SetValue(Button.BackgroundProperty, Brushes.Transparent);
            btn.SetValue(Button.BorderThicknessProperty, new Thickness(0));
            btn.SetValue(Button.CursorProperty, System.Windows.Input.Cursors.Hand);

            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.Gray));
            style.Setters.Add(new Setter(Button.FontWeightProperty, FontWeights.Normal));

            var trig = new DataTrigger
            {
                Binding = new System.Windows.Data.Binding("IsCurrent"),
                Value = true
            };
            trig.Setters.Add(new Setter(Button.ForegroundProperty, Brushes.Black));
            trig.Setters.Add(new Setter(Button.FontWeightProperty, FontWeights.Bold));
            style.Triggers.Add(trig);

            style.Setters.Add(new EventSetter(Button.ClickEvent, new RoutedEventHandler(PagerNumber_Click)));

            btn.SetValue(Button.StyleProperty, style);

            var txt = new FrameworkElementFactory(typeof(TextBlock));
            txt.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Number"));
            btn.AppendChild(txt);

            return new DataTemplate { VisualTree = btn };
        }

        private void SetLoading(bool isLoading)
        {
            try
            {
                if (LoadingPanel != null)
                {
                    LoadingPanel.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
                    LoadingPanel.IsHitTestVisible = isLoading;
                }
                this.Cursor = isLoading ? System.Windows.Input.Cursors.Wait : null;

                if (PrevBtnM != null) PrevBtnM.IsEnabled = !isLoading && _page > 1;
                if (NextBtnM != null) NextBtnM.IsEnabled = !isLoading && _page < _totalPages;
            }
            catch
            {
                // เงียบ
            }
        }

        // ===== หา ScrollViewer เจ้าบ้านแล้วเลื่อนขึ้นบนสุด =====
        private ScrollViewer? GetHostScrollViewer()
        {
            DependencyObject? cur = this;
            while (cur != null)
            {
                if (cur is ScrollViewer sv) return sv;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return null;
        }

        private void ScrollHostToTop()
        {
            Dispatcher.InvokeAsync(() =>
            {
                var sv = GetHostScrollViewer();
                sv?.ScrollToVerticalOffset(0);
            }, DispatcherPriority.Background);
        }

        // ===================== DB =====================
        private int QueryProductsCount(string q)
        {
            using var conn = new MySqlConnection(ConnStr);
            conn.Open();

            const string sql = @"
SELECT COUNT(*)
FROM products
WHERE
    (@q = '' OR name LIKE CONCAT('%', @q, '%')
              OR category LIKE CONCAT('%', @q, '%')
              OR subcategory LIKE CONCAT('%', @q, '%'))
AND (@cat = 'ทั้งหมด' OR TRIM(category) = TRIM(@cat))
AND (@sub = 'ทั้งหมด' OR TRIM(subcategory) = TRIM(@sub));";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@q", q ?? string.Empty);
            cmd.Parameters.AddWithValue("@cat", _category ?? "ทั้งหมด");
            cmd.Parameters.AddWithValue("@sub", _subcat ?? "ทั้งหมด");

            var obj = cmd.ExecuteScalar();
            return Convert.ToInt32(obj, CultureInfo.InvariantCulture);
        }

        private List<ProductItem> QueryProductsPage(int page, int take, string q, string sort)
        {
            var list = new List<ProductItem>();
            int skip = (page - 1) * _pageSize;

            using var conn = new MySqlConnection(ConnStr);
            conn.Open();

            string orderBy = sort switch
            {
                "price_asc" => "ORDER BY price ASC, id ASC",
                "price_desc" => "ORDER BY price DESC, id DESC",
                _ => "ORDER BY created_at DESC, id DESC"
            };

            string sql = $@"
SELECT id, name, category, subcategory, price, stock, main_image_path, created_at, description
FROM products
WHERE
    (@q = '' OR name LIKE CONCAT('%', @q, '%')
              OR category LIKE CONCAT('%', @q, '%')
              OR subcategory LIKE CONCAT('%', @q, '%'))
AND (@cat = 'ทั้งหมด' OR TRIM(category) = TRIM(@cat))
AND (@sub = 'ทั้งหมด' OR TRIM(subcategory) = TRIM(@sub))
{orderBy}
LIMIT @take OFFSET @skip;";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@q", q ?? string.Empty);
            cmd.Parameters.AddWithValue("@cat", _category ?? "ทั้งหมด");
            cmd.Parameters.AddWithValue("@sub", _subcat ?? "ทั้งหมด");
            cmd.Parameters.AddWithValue("@take", take);
            cmd.Parameters.AddWithValue("@skip", skip);

            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                var it = new ProductItem
                {
                    Id = SafeGetInt(rd, "id"),
                    Name = SafeGetString(rd, "name"),
                    Category = SafeGetString(rd, "category"),
                    SubCategory = SafeGetString(rd, "subcategory"),
                    Price = SafeGetDecimal(rd, "price"),
                    Stock = SafeGetInt(rd, "stock"),
                    MainImagePath = EnsureImageOrPlaceholder(SafeGetString(rd, "main_image_path"), SafeGetInt(rd, "id")),
                    CreatedAt = SafeGetDate(rd, "created_at"),
                    Description = SafeGetString(rd, "description")
                };

                list.Add(it);
            }
            return list;
        }

        // ===================== Card Events (ลบ/แก้ไข) =====================
        private async void Card_DeleteRequested(object? sender, ProductItemEventArgs e)
        {
            var p = e.Item;
            var confirm = MessageBox.Show(
                "ลบสินค้า: " + p.Name + " ?\nการลบนี้จะลบรูปภาพของสินค้าด้วย",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                (sender as ProductCardControl)?.ReleaseImageHandles();

                using var conn = new MySqlConnection(ConnStr);
                await conn.OpenAsync();
                using var tx = await conn.BeginTransactionAsync();

                using (var cmdI = new MySqlCommand(
                    "DELETE FROM product_images WHERE product_id=@id", conn, (MySqlTransaction)tx))
                {
                    cmdI.Parameters.AddWithValue("@id", p.Id);
                    await cmdI.ExecuteNonQueryAsync();
                }

                using (var cmdP = new MySqlCommand(
                    "DELETE FROM products WHERE id=@id", conn, (MySqlTransaction)tx))
                {
                    cmdP.Parameters.AddWithValue("@id", p.Id);
                    await cmdP.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();

                // ลบโฟลเดอร์รูป
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", p.Id.ToString());
                await SafeDeleteDirectory(folder);

                // รีโหลดเพจปัจจุบัน
                await LoadPageAsync();

                MessageBox.Show("ลบสินค้าเรียบร้อย", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("ลบไม่สำเร็จ: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Card_EditRequested(object? sender, ProductItemEventArgs e)
        {
            // เด้งอีเวนต์ให้ AdminWindow เป็นคนสลับไปหน้าจอแก้ไข
            EditRequested?.Invoke(this, e);
        }

        // ===================== Utils =====================
        private static async Task<bool> SafeDeleteDirectory(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return true;

            for (int i = 0; i < 3; i++)
            {
                try
                {
                    Directory.Delete(dir, true);
                    return true;
                }
                catch (IOException)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    await Task.Delay(150);
                }
                catch (UnauthorizedAccessException)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    await Task.Delay(150);
                }
            }
            return false;
        }

        private static string MakeAbs(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            if (Path.IsPathRooted(path)) return path;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path.TrimStart('\\', '/'));
        }

        private string EnsureImageOrPlaceholder(string? dbPath, int productId)
        {
            // 1) main_image_path ตาม DB
            var abs = MakeAbs(dbPath ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(abs) && File.Exists(abs)) return abs;

            // 2) หาไฟล์แรกใน Images/{id}
            var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", productId.ToString());
            if (Directory.Exists(folder))
            {
                var first = Directory.EnumerateFiles(folder)
                    .FirstOrDefault(f =>
                        f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(first))
                    return first;
            }

            // 3) placeholder
            var ph = MakeAbs(PlaceholderRel);
            return File.Exists(ph) ? ph : string.Empty;
        }

        private static string SafeGetString(DbDataReader r, string col)
        { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? string.Empty : r.GetString(i); }

        private static int SafeGetInt(DbDataReader r, string col)
        { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? 0 : r.GetInt32(i); }

        private static decimal SafeGetDecimal(DbDataReader r, string col)
        { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? 0m : r.GetDecimal(i); }

        private static DateTime SafeGetDate(DbDataReader r, string col)
        { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? DateTime.MinValue : r.GetDateTime(i); }
    }
}

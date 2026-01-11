using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MySql.Data.MySqlClient;
using Falcon1.Services;

namespace Falcon1
{
    public partial class Detail : UserControl
    {
        private int _productId;
        private ProductItem? _product;
        private readonly List<string> _thumbAbs = new();

        // กันเด้ง/กันลูป
        private bool _showingWarning = false;    // กัน MessageBox ซ้อน
        private bool _suppressQtyChange = false; // กัน TextChanged ยิงเองตอน set Text

        private const string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        public Detail()
        {
            InitializeComponent();

            // ปิด overlay เมื่อคลิกนอกการ์ด
            OverlayRoot.PreviewMouseLeftButtonDown += OverlayRoot_PreviewMouseLeftButtonDown;

            // ปิดด้วย ESC
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                    e.Handled = true;
                }
            };

            // ฟิลเตอร์/เตือนจำนวน
            QtyBox.PreviewTextInput += QtyBox_PreviewTextInput;
            QtyBox.PreviewKeyDown += QtyBox_PreviewKeyDown;
            DataObject.AddPastingHandler(QtyBox, QtyBox_PasteBlock);
            QtyBox.TextChanged += QtyBox_TextChanged;

            if (DesignerProperties.GetIsInDesignMode(this))
            {
                Visibility = Visibility.Visible;
            }
        }

        // เปิด / ปิด
        public void Open(int productId)
        {
            _productId = productId;
            if (!DesignerProperties.GetIsInDesignMode(this))
                LoadProduct();

            Visibility = Visibility.Visible;
            Focus();
        }

        public void Close() => Visibility = Visibility.Collapsed;

        // ===== Overlay click logic =====
        private void OverlayRoot_PreviewMouseLeftButtonDown(object? sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (IsInsideCard(src)) return;
            Close();
            e.Handled = true;
        }

        private bool IsInsideCard(DependencyObject? node)
        {
            while (node != null)
            {
                if (ReferenceEquals(node, CardRoot)) return true;
                node = VisualTreeHelper.GetParent(node);
            }
            return false;
        }

        // ===== Helper =====
        private static string SafeText(string? s) => string.IsNullOrWhiteSpace(s) ? "ไม่มีข้อมูล" : s!;
        private static string SafeInt(int v) => v >= 0 ? v.ToString() : "ไม่มีข้อมูล";

        private static string SafeMoney(decimal v)
        {
            if (v <= 0) return "ไม่มีข้อมูล";
            var th = new CultureInfo("th-TH");
            return v.ToString("#,##0", th) + " ฿";
        }

        private static string ToAbs(string? rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return string.Empty;
            if (Path.IsPathRooted(rel)) return rel;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, rel.TrimStart('\\', '/'));
        }

        private static BitmapImage? SafeBitmap(string? abs)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(abs) || !File.Exists(abs)) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(abs, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private static int ParseQty(string? t)
        {
            if (!int.TryParse(t, out var q) || q < 1) q = 1;
            if (q > 9999) q = 9999;
            return q;
        }

        // ===== โหลดข้อมูลสินค้า =====
        private void LoadProduct()
        {
            try
            {
                using var conn = new MySqlConnection(ConnStr);
                conn.Open();

                using (var cmd = new MySqlCommand(@"
SELECT id, COALESCE(name,'') AS name,
       COALESCE(category,'') AS category,
       COALESCE(subcategory,'') AS subcategory,
       COALESCE(description,'') AS description,
       COALESCE(main_image_path,'') AS main_image_path,
       COALESCE(price,0) AS price,
       COALESCE(stock,0) AS stock
FROM products WHERE id=@id LIMIT 1;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", _productId);
                    using var rdr = cmd.ExecuteReader();
                    if (!rdr.Read())
                    {
                        MessageBox.Show("ไม่พบสินค้านี้ในระบบ", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        Close();
                        return;
                    }

                    _product = new ProductItem
                    {
                        Id = rdr.GetInt32("id"),
                        Name = rdr["name"].ToString() ?? "",
                        Category = rdr["category"].ToString() ?? "",
                        SubCategory = rdr["subcategory"].ToString() ?? "",
                        Description = rdr["description"].ToString() ?? "",
                        Price = Convert.ToDecimal(rdr["price"]),
                        Stock = Convert.ToInt32(rdr["stock"]),
                        MainImagePath = ToAbs(rdr["main_image_path"].ToString() ?? "")
                    };
                }

                // ===== เซ็ต UI =====
                TitleText.Text = SafeText(_product?.Name);

                // แสดง "Category – SubCategory"
                string cat = SafeText(_product?.Category);
                string sup = SafeText(_product?.SubCategory);
                CatText.Text = cat + " – " + sup;

                // (ตัดรหัสสินค้าออก: ไม่ตั้งค่า SkuText อีกแล้ว)
                DescText.Text = SafeText(_product?.Description);
                PriceText.Text = SafeMoney(_product?.Price ?? 0);
                StockText.Text = SafeInt(_product?.Stock ?? -1);

                // ภาพหลัก
                string mainAbs = _product?.MainImagePath ?? "";
                if (string.IsNullOrWhiteSpace(mainAbs) || !File.Exists(mainAbs))
                    mainAbs = ToAbs("Images/no-image.png");
                MainImage.Source = SafeBitmap(mainAbs);

                // ดึงรูปเสริมทั้งหมด
                _thumbAbs.Clear();
                using (var cmdImg = new MySqlCommand(@"
SELECT COALESCE(image_path,'') AS image_path
FROM product_images WHERE product_id=@pid
ORDER BY sort_order ASC, id ASC;", conn))
                {
                    cmdImg.Parameters.AddWithValue("@pid", _productId);
                    using var r = cmdImg.ExecuteReader();
                    while (r.Read())
                    {
                        var abs = ToAbs(r["image_path"].ToString() ?? "");
                        if (!string.IsNullOrWhiteSpace(abs))
                            _thumbAbs.Add(abs);
                    }
                }

                // ส่งรูปหลักเป็นตัวแรก + กันซ้ำ + เลือกอัตโนมัติ
                PopulateThumbs(mainAbs);

                // Qty เริ่มต้น (กัน TextChanged ยิงเอง)
                QtyBox.TextChanged -= QtyBox_TextChanged;
                QtyBox.Text = "1";
                QtyBox.TextChanged += QtyBox_TextChanged;

                // คุม UI ตาม stock
                ApplyStockState();
            }
            catch (Exception ex)
            {
                MessageBox.Show("โหลดข้อมูลไม่สำเร็จ: " + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ===== ใส่รูปหลักเป็นตัวแรก + กันซ้ำ + เลือกรูปแรกอัตโนมัติ =====
        private void PopulateThumbs(string mainAbs)
        {
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var thumbs = new List<BitmapImage>();

            BitmapImage? Fallback() => SafeBitmap(ToAbs("Images/no-image.png"));

            void AddOne(string? abs)
            {
                if (string.IsNullOrWhiteSpace(abs)) return;
                string absPath = Path.IsPathRooted(abs) ? abs : ToAbs(abs);
                if (!added.Add(absPath)) return;

                var bmp = SafeBitmap(absPath) ?? Fallback();
                if (bmp != null) thumbs.Add(bmp);
            }

            // 1) รูปหลักก่อน
            AddOne(mainAbs);

            // 2) ตามด้วยรูปเสริมทั้งหมด
            foreach (var abs in _thumbAbs) AddOne(abs);

            if (thumbs.Count == 0) thumbs.Add(Fallback()!);

            ThumbRepeater.ItemsSource = thumbs;

            // เลือกรูปแรกอัตโนมัติ
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var cp = (ContentPresenter?)ThumbRepeater.ItemContainerGenerator.ContainerFromIndex(0);
                if (cp != null)
                {
                    var rb = FindVisualChild<RadioButton>(cp);
                    if (rb != null) rb.IsChecked = true;
                }
            }), DispatcherPriority.Background);
        }

        private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) return t;
                var found = FindVisualChild<T>(child);
                if (found != null) return found;
            }
            return null;
        }

        private void Thumb_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton rb && rb.Tag is ImageSource src)
                MainImage.Source = src;
        }

        // ===== คุมสภาพ UI ตาม stock =====
        private void ApplyStockState()
        {
            int stock = _product?.Stock ?? 0;
            bool hasStock = stock > 0;

            _suppressQtyChange = true;
            QtyBox.Text = hasStock
                ? (string.IsNullOrWhiteSpace(QtyBox.Text) ? "1" : QtyBox.Text)
                : "0";
            _suppressQtyChange = false;

            QtyBox.IsEnabled = hasStock;
            PlusBtn.IsEnabled = hasStock;
            MinusBtn.IsEnabled = hasStock;

            ActionsPanel.Visibility = hasStock ? Visibility.Visible : Visibility.Collapsed;
            SoldOutOverlay.Visibility = hasStock ? Visibility.Collapsed : Visibility.Visible;
        }

        // ===== กรองการพิมพ์จำนวน =====
        private void QtyBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !int.TryParse(e.Text, out _);
        }

        private void QtyBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.OemMinus || e.Key == Key.Subtract ||
                e.Key == Key.Add || e.Key == Key.OemPlus ||
                e.Key == Key.Space)
                e.Handled = true;
        }

        private void QtyBox_PasteBlock(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(typeof(string)))
            {
                string text = (string)e.DataObject.GetData(typeof(string))!;
                if (!int.TryParse(text, out _)) e.CancelCommand();
            }
            else e.CancelCommand();
        }

        // ===== ตรวจค่า + เตือนแบบไม่ซ้อน =====
        private void QtyBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_product == null || _suppressQtyChange) return;

            int stock = _product.Stock;

            // หมดสต๊อก: บังคับเป็น "0" เงียบ ๆ
            if (stock <= 0)
            {
                if (QtyBox.Text != "0")
                {
                    _suppressQtyChange = true;
                    QtyBox.Text = "0";
                    QtyBox.CaretIndex = QtyBox.Text.Length;
                    _suppressQtyChange = false;
                }
                return;
            }

            if (_showingWarning) return; // กัน popup ซ้อน

            int q;
            if (!int.TryParse(QtyBox.Text, out q) || q < 1)
            {
                ShowWarning("ตลกน้อง กรอกแต่ตัวเลขครับ");
                q = 1;
            }
            else if (q > stock)
            {
                ShowWarning("ตลกน้อง สินค้าเกินจำนวนแล้ว");
                q = stock;
            }

            if (QtyBox.Text != q.ToString())
            {
                _suppressQtyChange = true;
                QtyBox.Text = q.ToString();
                QtyBox.CaretIndex = QtyBox.Text.Length;
                _suppressQtyChange = false;
            }
        }

        private void ShowWarning(string msg)
        {
            if (_showingWarning) return;
            try
            {
                _showingWarning = true;
                MessageBox.Show(msg, "คำเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _showingWarning = false;
            }
        }

        // ===== ปุ่มจำนวน / ตะกร้า =====
        private void IncQty_Click(object sender, RoutedEventArgs e)
        {
            if (_product == null || _product.Stock <= 0) return;
            int q = ParseQty(QtyBox.Text);
            QtyBox.Text = (q + 1).ToString();
        }

        private void DecQty_Click(object sender, RoutedEventArgs e)
        {
            if (_product == null || _product.Stock <= 0) return;
            int q = ParseQty(QtyBox.Text);
            if (q > 1) q--;
            QtyBox.Text = q.ToString();
        }

        private void AddToCart_Click(object sender, RoutedEventArgs e)
        {
            if (_product == null) return;

            if (_product.Stock <= 0)
            {
                MessageBox.Show("สินค้าหมดสต๊อกครับ", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int qty = ParseQty(QtyBox.Text);
            CartService.Instance.Add(_product, qty);
            MessageBox.Show("เพิ่ม \"" + _product.Name + "\" x" + qty.ToString() + " ลงตะกร้าแล้ว ✅",
                            "Cart", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        private async void BuyNow_Click(object sender, RoutedEventArgs e)
        {
            if (_product == null) return;

            if (_product.Stock <= 0)
            {
                MessageBox.Show("สินค้าหมดสต๊อกครับ", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var qty = ParseQty(QtyBox.Text);

            if (!CurrentUser.IsLoggedIn)
            {
                MessageBox.Show("กรุณาเข้าสู่ระบบก่อนสั่งซื้อ", "Warning",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                CartService.Instance.Clear();
                CartService.Instance.Add(_product, qty);

                string uname = string.IsNullOrWhiteSpace(CurrentUser.Username)
                               ? "Guest"
                               : CurrentUser.Username;

                int orderId = await OrderService.SaveOrder(CurrentUser.Id, uname);

                var pdf = ReceiptService.GenerateReceiptFromDb(orderId);
                ReceiptService.Open(pdf);
                CartService.Instance.Clear();

                MessageBox.Show("สั่งซื้อสำเร็จ! ใบเสร็จ #" + orderId.ToString(),
                                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("ทำรายการไม่สำเร็จ: " + ex.Message, "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}

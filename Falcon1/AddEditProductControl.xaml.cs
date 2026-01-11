using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MySql.Data.MySqlClient;

namespace Falcon1.Controls
{
    // ===== EventArgs สำหรับ Saved =====
    public sealed class ProductSavedEventArgs : EventArgs
    {
        public int ProductId { get; }
        public bool IsEdit { get; }
        public ProductSavedEventArgs(int productId, bool isEdit)
        {
            ProductId = productId;
            IsEdit = isEdit;
        }
    }

    public partial class AddEditProductControl : UserControl
    {
        // ===== Events =====
        public event EventHandler? Canceled;
        public event EventHandler<ProductSavedEventArgs>? Saved;

        // ===== State / Paths =====
        private string? mainImagePath = null;         // รูปหลักใหม่ (ถ้าอัปใหม่)
        private string? existingMainImagePath = null; // รูปหลักเดิมแบบ absolute
        private string? existingMainImageRel = null;  // รูปหลักเดิมแบบ relative (ตามที่เก็บใน DB)

        // เก็บ path รูปเสริม (สูงสุด 6)
        private readonly string?[] extraImagePaths = new string?[6];

        // กัน insert ซ้ำ + ต่อ sort_order ตอนแก้ไข
        private readonly HashSet<string> _existingExtraAbsPaths = new(StringComparer.OrdinalIgnoreCase);
        private int _maxSortOrder = 0;

        // เก็บรายการรูปเสริมเดิม (มี id สำหรับลบ/อัปเดต)
        private sealed class ExistingExtra
        {
            public int Id;
            public string Rel = "";
            public string Abs = "";
            public int Sort;
        }
        private readonly List<ExistingExtra> _existingExtras = new();

        // โหมดเพิ่ม/แก้
        private bool _isEditMode = false;
        private int _editProductId = 0;

        // DB
        private readonly string connStr = "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        // หมวดหมู่
        private readonly Dictionary<string, List<string>> _categoryMap;

        public AddEditProductControl()
        {
            InitializeComponent();

            _categoryMap = new Dictionary<string, List<string>>
            {
                { "Airsoft",   new List<string> { "AEG (Automatic Electric Gun)", "GBB (Gas Blow Back)", "Sniper / DMR", "Pistol (Airsoft)" }},
                { "BBs & Fuel",new List<string> { "Airsoft BBs", "Green Gas / Propane", "CO2 Cartridges" }},
                { "Accessories", new List<string> { "Magazine", "Batteries", "Optics", "Suppressor Muzzle", "External Parts" }},
            };

            CategoryBox.ItemsSource = _categoryMap.Keys.ToList();
            CategoryBox.SelectedIndex = 0;

            SubCategoryBox.ItemsSource = _categoryMap.Values.First();
            SubCategoryBox.SelectedIndex = 0;

            CategoryBox.SelectionChanged += (s, e) =>
            {
                var selected = CategoryBox.SelectedItem as string;
                if (!string.IsNullOrWhiteSpace(selected) && _categoryMap.ContainsKey(selected))
                {
                    SubCategoryBox.ItemsSource = _categoryMap[selected];
                    SubCategoryBox.SelectedIndex = 0;
                }
            };

            // เริ่มต้น placeholder
            ToggleMainPlaceholder(true);
            ToggleExtrasPlaceholder(true);

            // บังคับคอนเทนเนอร์รูปเสริมให้ชิดบน (กันลอยกลางเวลารูปไม่ครบแถว)
            ForceExtrasStickTop();
        }

        // ================================
        // Utilities
        // ================================
        private static bool IsImageFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext is ".png" or ".jpg" or ".jpeg" or ".bmp";
        }

        private static BitmapImage LoadBitmap(string path, int? decodeWidth = null)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.RelativeOrAbsolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            if (decodeWidth.HasValue && decodeWidth.Value > 0)
                bmp.DecodePixelWidth = decodeWidth.Value;
            bmp.EndInit();
            return bmp;
        }

        private ImageSource? SafeLoad(string path, int? decodeWidth = null)
        {
            try { return LoadBitmap(path, decodeWidth); }
            catch { return null; }
        }

        private string MakeAbsoluteImagePath(string? pathFromDb)
        {
            if (string.IsNullOrWhiteSpace(pathFromDb)) return string.Empty;
            if (Path.IsPathRooted(pathFromDb)) return pathFromDb;
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, pathFromDb.TrimStart('\\', '/'));
        }

        private static bool TryDeleteAppFile(string? relOrAbs)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(relOrAbs)) return false;

                string abs = relOrAbs!;
                if (!Path.IsPathRooted(abs))
                    abs = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relOrAbs!.TrimStart('\\', '/'));

                string appRoot = AppDomain.CurrentDomain.BaseDirectory;
                if (!abs.StartsWith(appRoot, StringComparison.OrdinalIgnoreCase)) return false;
                if (!File.Exists(abs)) return false;

                File.Delete(abs);
                return true;
            }
            catch { return false; }
        }

        private int FirstEmptyIndex()
        {
            for (int i = 0; i < extraImagePaths.Length; i++)
                if (string.IsNullOrWhiteSpace(extraImagePaths[i])) return i;
            return -1;
        }

        // ================================
        // UI helpers
        // ================================
        private void ToggleMainPlaceholder(bool show)
        {
            MainPlaceholder.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            MainImage.Visibility = show ? Visibility.Collapsed : Visibility.Visible;

            if (MainDeleteBtn != null)
                MainDeleteBtn.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ToggleExtrasPlaceholder(bool show)
        {
            ExtrasPlaceholder.Visibility = show && ExtrasWrap.Children.Count == 0
                ? Visibility.Visible : Visibility.Collapsed;
        }

        // ================================
        // Extra thumbnails
        // ================================
        private void AddExtraThumb(int index, ImageSource src, string path)
        {
            var container = new Grid { Margin = new Thickness(6) };

            var img = new Image
            {
                Source = src,
                Tag = index,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true,
                ToolTip = "คลิกเพื่อแทนที่รูป / กด ✕ เพื่อลบ"
            };

            if (TryFindResource("ThumbImage") is Style thumbStyle)
                img.Style = thumbStyle;

            img.MouseLeftButtonUp += (s, e) =>
            {
                var dlg = new OpenFileDialog
                {
                    Title = $"Select image (slot {index + 1})",
                    Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp"
                };
                if (dlg.ShowDialog() == true)
                {
                    extraImagePaths[index] = dlg.FileName;
                    var srcNew = SafeLoad(dlg.FileName, 300);
                    if (srcNew != null) img.Source = srcNew;
                }
            };

            var delBtn = new Button
            {
                Content = "✕",
                Style = (Style)FindResource("CloseIconBtn"),
                Margin = new Thickness(0, 4, 4, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top
            };
            delBtn.Click += (s, e) =>
            {
                extraImagePaths[index] = null;
                RepackImages();
            };

            container.Children.Add(img);
            container.Children.Add(delBtn);

            ExtrasWrap.Children.Add(container);
            ToggleExtrasPlaceholder(false);
        }

        private void RepackImages()
        {
            var filled = extraImagePaths.Where(p => !string.IsNullOrWhiteSpace(p)).Take(6).ToList();
            for (int i = 0; i < extraImagePaths.Length; i++) extraImagePaths[i] = null;

            ExtrasWrap.Children.Clear();

            for (int i = 0; i < filled.Count && i < 6; i++)
            {
                extraImagePaths[i] = filled[i];
                var src = SafeLoad(filled[i]!, 300);
                if (src != null) AddExtraThumb(i, src, filled[i]!);
            }

            ToggleExtrasPlaceholder(true);
            ForceExtrasStickTop();
        }

        // ทำให้โซนรูปเสริมชิดบนเสมอ
        private void ForceExtrasStickTop()
        {
            if (this.FindName("ExtrasWrap") is FrameworkElement extras)
            {
                extras.VerticalAlignment = VerticalAlignment.Top;

                if (extras is WrapPanel wp)
                {
                    wp.HorizontalAlignment = HorizontalAlignment.Left;
                    wp.VerticalAlignment = VerticalAlignment.Top;
                }
                else if (extras is UniformGrid ug)
                {
                    ug.HorizontalAlignment = HorizontalAlignment.Left;
                    ug.VerticalAlignment = VerticalAlignment.Top;
                }

                if (extras.Parent is FrameworkElement p1)
                {
                    p1.VerticalAlignment = VerticalAlignment.Top;

                    if (p1 is ContentControl cc) cc.VerticalContentAlignment = VerticalAlignment.Top;
                    if (p1 is Border b) b.VerticalAlignment = VerticalAlignment.Top;

                    if (p1.Parent is FrameworkElement p2)
                    {
                        p2.VerticalAlignment = VerticalAlignment.Top;
                        if (p2 is ContentControl cc2) cc2.VerticalContentAlignment = VerticalAlignment.Top;
                        if (p2 is Border b2) b2.VerticalAlignment = VerticalAlignment.Top;
                    }
                }
            }

            if (this.FindName("ExtrasPlaceholder") is FrameworkElement ph)
            {
                ph.VerticalAlignment = VerticalAlignment.Top;
            }
        }

        // ================================
        // Public API: โหลดเดิมเพื่อแก้ไข
        // ================================
        public void LoadForEdit(Falcon1.ProductItem item)
        {
            if (item == null) return;

            _isEditMode = true;
            _editProductId = item.Id;

            HeaderTitle.Text = $"Edit Product — ID: {item.Id}";
            SaveButton.Content = "Update Product";

            // ฟอร์มพื้นฐาน
            NameBox.Text = item.Name ?? string.Empty;

            // Category & Sub
            if (!string.IsNullOrWhiteSpace(item.Category) && _categoryMap.ContainsKey(item.Category))
                CategoryBox.SelectedItem = item.Category;
            else
                CategoryBox.SelectedIndex = 0;

            var subs = SubCategoryBox.ItemsSource as IEnumerable<string>;
            if (!string.IsNullOrWhiteSpace(item.SubCategory) && subs != null && subs.Contains(item.SubCategory))
                SubCategoryBox.SelectedItem = item.SubCategory;
            else
                SubCategoryBox.SelectedIndex = 0;

            PriceBox.Text = item.Price.ToString("N2", CultureInfo.CurrentCulture);
            StockBox.Text = item.Stock.ToString();
            DescBox.Text = item.Description ?? string.Empty;

            // รูปหลัก (จาก DB)
            existingMainImagePath = MakeAbsoluteImagePath(item.MainImagePath);
            existingMainImageRel = item.MainImagePath; // เก็บ relative ไว้ลบตอนเปลี่ยน/ลบ

            mainImagePath = null; // ยังไม่อัปใหม่
            if (!string.IsNullOrWhiteSpace(existingMainImagePath) && File.Exists(existingMainImagePath))
            {
                var src = SafeLoad(existingMainImagePath);
                if (src != null)
                {
                    MainImage.Source = src;
                    ToggleMainPlaceholder(false);
                }
                else
                {
                    ToggleMainPlaceholder(true);
                }
            }
            else
            {
                ToggleMainPlaceholder(true);
            }

            // โหลดรูปเสริมจาก DB
            for (int i = 0; i < extraImagePaths.Length; i++) extraImagePaths[i] = null;
            ExtrasWrap.Children.Clear();
            _existingExtraAbsPaths.Clear();
            _existingExtras.Clear();
            _maxSortOrder = 0;

            try
            {
                using var conn = new MySqlConnection(connStr);
                conn.Open();
                using var cmd = new MySqlCommand(
                    "SELECT id, image_path, sort_order FROM product_images " +
                    "WHERE product_id=@pid ORDER BY sort_order ASC, id ASC", conn);
                cmd.Parameters.AddWithValue("@pid", item.Id);
                using var rd = cmd.ExecuteReader();

                int idx = 0;
                while (rd.Read() && idx < 6)
                {
                    int imgId = rd.IsDBNull(0) ? 0 : rd.GetInt32(0);
                    string rel = rd.IsDBNull(1) ? "" : rd.GetString(1);
                    int orderNo = rd.IsDBNull(2) ? 0 : rd.GetInt32(2);
                    _maxSortOrder = Math.Max(_maxSortOrder, orderNo);

                    string abs = MakeAbsoluteImagePath(rel);
                    if (!string.IsNullOrWhiteSpace(abs) && File.Exists(abs))
                    {
                        _existingExtras.Add(new ExistingExtra { Id = imgId, Rel = rel, Abs = abs, Sort = orderNo });
                        _existingExtraAbsPaths.Add(abs);

                        extraImagePaths[idx] = abs;
                        var src = SafeLoad(abs, 300);
                        if (src != null) AddExtraThumb(idx, src, abs);
                        idx++;
                    }
                }
            }
            catch
            {
                // ignore เพื่อให้ UI ใช้งานต่อได้
            }

            ToggleExtrasPlaceholder(true);
            ForceExtrasStickTop();
        }

        // ================================
        // Upload buttons
        // ================================
        private void UploadMain_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Select main image",
                Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp"
            };
            if (dlg.ShowDialog() == true)
            {
                mainImagePath = dlg.FileName;
                var src = SafeLoad(mainImagePath);
                if (src != null)
                {
                    MainImage.Source = src;
                    ToggleMainPlaceholder(false);
                }
            }
        }

        private void UploadExtras_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Select extra images (multi)",
                Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp",
                Multiselect = true
            };
            if (dlg.ShowDialog() == true)
            {
                int idx = FirstEmptyIndex();
                foreach (var f in dlg.FileNames)
                {
                    if (idx == -1) break;
                    if (!IsImageFile(f)) continue;

                    extraImagePaths[idx] = f;
                    var src = SafeLoad(f, 300);
                    if (src != null) AddExtraThumb(idx, src, f);

                    idx = FirstEmptyIndex();
                }
                ToggleExtrasPlaceholder(true);
                ForceExtrasStickTop();
            }
        }

        // ================================
        // Drag & Drop (Main)
        // ================================
        private void MainDropZone_DragEnter(object sender, DragEventArgs e) => e.Effects = DragDropEffects.Copy;
        private void MainDropZone_DragOver(object sender, DragEventArgs e) => e.Effects = DragDropEffects.Copy;
        private void MainDropZone_DragLeave(object sender, DragEventArgs e) { /* no-op */ }
        private void MainDropZone_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            var f = files?.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(f) || !IsImageFile(f)) return;

            mainImagePath = f;
            var src = SafeLoad(f);
            if (src != null)
            {
                MainImage.Source = src;
                ToggleMainPlaceholder(false);
            }
        }

        // ================================
        // Drag & Drop (Extras)
        // ================================
        private void ExtrasDropZone_DragEnter(object sender, DragEventArgs e) => e.Effects = DragDropEffects.Copy;
        private void ExtrasDropZone_DragOver(object sender, DragEventArgs e) => e.Effects = DragDropEffects.Copy;
        private void ExtrasDropZone_DragLeave(object sender, DragEventArgs e) { /* no-op */ }
        private void ExtrasDropZone_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = ((string[])e.Data.GetData(DataFormats.FileDrop)).Where(IsImageFile).ToList();
            int idx = FirstEmptyIndex();
            foreach (var f in files)
            {
                if (idx == -1) break;
                extraImagePaths[idx] = f;
                var src = SafeLoad(f, 300);
                if (src != null) AddExtraThumb(idx, src, f);
                idx = FirstEmptyIndex();
            }
            ToggleExtrasPlaceholder(true);
            ForceExtrasStickTop();
        }

        // ================================
        // ปุ่มลบรูปหลัก (✕) — ลบจริงในโหมดแก้ไข
        // ================================
        private void DeleteMainImage_Click(object sender, RoutedEventArgs e)
        {
            // เคลียร์ UI
            MainImage.Source = null;
            mainImagePath = null;

            // ถ้าแก้ไข: ลบไฟล์เดิม + เคลียร์คอลัมน์ใน DB
            if (_isEditMode && _editProductId > 0)
            {
                try
                {
                    using var conn = new MySqlConnection(connStr);
                    conn.Open();

                    string? currentRel = null;
                    using (var q = new MySqlCommand("SELECT main_image_path FROM products WHERE id=@id", conn))
                    {
                        q.Parameters.AddWithValue("@id", _editProductId);
                        var o = q.ExecuteScalar();
                        currentRel = (o == DBNull.Value || o == null) ? null : Convert.ToString(o);
                    }

                    if (!string.IsNullOrWhiteSpace(currentRel))
                        TryDeleteAppFile(currentRel);

                    using var up = new MySqlCommand("UPDATE products SET main_image_path=NULL WHERE id=@id", conn);
                    up.Parameters.AddWithValue("@id", _editProductId);
                    up.ExecuteNonQuery();

                    existingMainImagePath = null;
                    existingMainImageRel = null;
                }
                catch { /* ignore */ }
            }

            ToggleMainPlaceholder(true);
        }

        // ================================
        // Add / Update DB
        // ================================
        private void AddOrUpdateProduct_Click(object sender, RoutedEventArgs e)
        {
            // validate
            if (string.IsNullOrWhiteSpace(NameBox.Text))
            {
                MessageBox.Show("Please enter product name.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!TryParsePrice(PriceBox.Text, out var price) || price <= 0)
            {
                MessageBox.Show("Invalid price.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(StockBox.Text, out var stock) || stock < 0)
            {
                MessageBox.Show("Invalid stock.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!_isEditMode && string.IsNullOrWhiteSpace(mainImagePath))
            {
                MessageBox.Show("Please select a main image.", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                string baseImgFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images");
                Directory.CreateDirectory(baseImgFolder);

                if (!_isEditMode)
                {
                    long productId = 0;
                    using (var conn = new MySqlConnection(connStr))
                    {
                        conn.Open();
                        using var tx = conn.BeginTransaction();
                        try
                        {
                            using (var cmd = new MySqlCommand(
                                "INSERT INTO products (name, category, subcategory, price, stock, description, created_at) " +
                                "VALUES (@n,@c,@sc,@p,@s,@d, NOW())",
                                conn, tx))
                            {
                                cmd.Parameters.AddWithValue("@n", NameBox.Text.Trim());
                                cmd.Parameters.AddWithValue("@c", (CategoryBox.SelectedItem as string) ?? CategoryBox.Text.Trim());
                                cmd.Parameters.AddWithValue("@sc", (SubCategoryBox.SelectedItem as string) ?? SubCategoryBox.Text.Trim());
                                cmd.Parameters.AddWithValue("@p", price);
                                cmd.Parameters.AddWithValue("@s", stock);
                                cmd.Parameters.AddWithValue("@d", DescBox?.Text?.Trim() ?? string.Empty);
                                cmd.ExecuteNonQuery();

                                productId = cmd.LastInsertedId;
                                if (productId == 0)
                                {
                                    using var cmd2 = new MySqlCommand("SELECT LAST_INSERT_ID()", conn, tx);
                                    productId = Convert.ToInt64(cmd2.ExecuteScalar());
                                }
                            }

                            // main image
                            string productFolder = Path.Combine(baseImgFolder, productId.ToString());
                            Directory.CreateDirectory(productFolder);

                            if (!string.IsNullOrWhiteSpace(mainImagePath))
                            {
                                string mainFileName = Path.GetFileName(mainImagePath!);
                                string mainUnique = $"{Guid.NewGuid():N}".Substring(0, 8) + "_" + mainFileName;
                                string mainDest = Path.Combine(productFolder, mainUnique);
                                File.Copy(mainImagePath!, mainDest, true);

                                string mainStoredPath = $"Images/{productId}/{mainUnique}";
                                using (var updateCmd = new MySqlCommand(
                                    "UPDATE products SET main_image_path=@m WHERE id=@id", conn, tx))
                                {
                                    updateCmd.Parameters.AddWithValue("@m", mainStoredPath);
                                    updateCmd.Parameters.AddWithValue("@id", productId);
                                    updateCmd.ExecuteNonQuery();
                                }
                            }

                            // extra images
                            int order = 1;
                            foreach (var path in extraImagePaths)
                            {
                                if (string.IsNullOrWhiteSpace(path)) continue;

                                string fileName = Path.GetFileName(path);
                                string uniq = $"{Guid.NewGuid():N}".Substring(0, 8) + "_" + fileName;
                                string dest = Path.Combine(productFolder, uniq);
                                File.Copy(path, dest, true);

                                string stored = $"Images/{productId}/{uniq}";
                                using var imgCmd = new MySqlCommand(
                                    "INSERT INTO product_images (product_id, image_path, sort_order, created_at) VALUES (@pid,@p,@o, NOW())",
                                    conn, tx);
                                imgCmd.Parameters.AddWithValue("@pid", productId);
                                imgCmd.Parameters.AddWithValue("@p", stored);
                                imgCmd.Parameters.AddWithValue("@o", order++);
                                imgCmd.ExecuteNonQuery();
                            }

                            tx.Commit();
                        }
                        catch
                        {
                            try { tx.Rollback(); } catch { /* ignore */ }
                            throw;
                        }
                    }

                    MessageBox.Show("Product added successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    Saved?.Invoke(this, new ProductSavedEventArgs((int)productId, false));
                }
                else
                {
                    using var conn = new MySqlConnection(connStr);
                    conn.Open();

                    using (var cmd = new MySqlCommand(
                        "UPDATE products SET name=@n, category=@c, subcategory=@sc, price=@p, stock=@s, description=@d WHERE id=@id", conn))
                    {
                        cmd.Parameters.AddWithValue("@n", NameBox.Text.Trim());
                        cmd.Parameters.AddWithValue("@c", (CategoryBox.SelectedItem as string) ?? CategoryBox.Text.Trim());
                        cmd.Parameters.AddWithValue("@sc", (SubCategoryBox.SelectedItem as string) ?? SubCategoryBox.Text.Trim());
                        cmd.Parameters.AddWithValue("@p", price);
                        cmd.Parameters.AddWithValue("@s", stock);
                        cmd.Parameters.AddWithValue("@d", DescBox?.Text?.Trim() ?? string.Empty);
                        cmd.Parameters.AddWithValue("@id", _editProductId);
                        cmd.ExecuteNonQuery();
                    }

                    string productFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", _editProductId.ToString());
                    Directory.CreateDirectory(productFolder);

                    // ===== ลบรูปเสริมที่ถูกเอาออกจาก UI =====
                    var currentAbs = new HashSet<string>(
                        extraImagePaths.Where(p => !string.IsNullOrWhiteSpace(p))!,
                        StringComparer.OrdinalIgnoreCase);

                    var toDelete = _existingExtras.Where(x => !currentAbs.Contains(x.Abs)).ToList();

                    foreach (var ex in toDelete)
                    {
                        using (var del = new MySqlCommand("DELETE FROM product_images WHERE id=@id", conn))
                        {
                            del.Parameters.AddWithValue("@id", ex.Id);
                            del.ExecuteNonQuery();
                        }

                        try
                        {
                            string abs = MakeAbsoluteImagePath(ex.Rel);
                            if (!string.IsNullOrWhiteSpace(abs) &&
                                abs.StartsWith(AppDomain.CurrentDomain.BaseDirectory, StringComparison.OrdinalIgnoreCase) &&
                                File.Exists(abs))
                            {
                                File.Delete(abs);
                            }
                        }
                        catch { /* ignore */ }
                    }

                    // ===== เพิ่มรูปใหม่ + รีออเดอร์ sort_order ตามลำดับใน UI =====
                    var oldMap = _existingExtras
                        .Where(x => currentAbs.Contains(x.Abs))
                        .ToDictionary(x => x.Abs, x => x.Id, StringComparer.OrdinalIgnoreCase);

                    int order = 1;
                    for (int i = 0; i < extraImagePaths.Length; i++)
                    {
                        var path = extraImagePaths[i];
                        if (string.IsNullOrWhiteSpace(path)) continue;

                        if (oldMap.TryGetValue(path, out int keepId))
                        {
                            using var up = new MySqlCommand("UPDATE product_images SET sort_order=@o WHERE id=@id", conn);
                            up.Parameters.AddWithValue("@o", order++);
                            up.Parameters.AddWithValue("@id", keepId);
                            up.ExecuteNonQuery();
                        }
                        else if (!_existingExtraAbsPaths.Contains(path))
                        {
                            string fileName = Path.GetFileName(path);
                            string uniq = $"{Guid.NewGuid():N}".Substring(0, 8) + "_" + fileName;
                            string dest = Path.Combine(productFolder, uniq);
                            File.Copy(path, dest, true);

                            string storedRel = $"Images/{_editProductId}/{uniq}";
                            using var imgCmd = new MySqlCommand(
                                "INSERT INTO product_images (product_id, image_path, sort_order, created_at) VALUES (@pid,@p,@o, NOW())",
                                conn);
                            imgCmd.Parameters.AddWithValue("@pid", _editProductId);
                            imgCmd.Parameters.AddWithValue("@p", storedRel);
                            imgCmd.Parameters.AddWithValue("@o", order++);
                            imgCmd.ExecuteNonQuery();
                        }
                    }

                    // ===== อัปเดตรูปหลักถ้าเลือกใหม่ (ลบเก่าก่อน) =====
                    if (!string.IsNullOrWhiteSpace(mainImagePath))
                    {
                        TryDeleteAppFile(existingMainImageRel);

                        string mainFileName = Path.GetFileName(mainImagePath);
                        string mainUnique = $"{Guid.NewGuid():N}".Substring(0, 8) + "_" + mainFileName;
                        string mainDest = Path.Combine(productFolder, mainUnique);
                        File.Copy(mainImagePath, mainDest, true);

                        string mainStoredPath = $"Images/{_editProductId}/{mainUnique}";
                        using var updateCmd = new MySqlCommand(
                            "UPDATE products SET main_image_path=@m WHERE id=@id", conn);
                        updateCmd.Parameters.AddWithValue("@m", mainStoredPath);
                        updateCmd.Parameters.AddWithValue("@id", _editProductId);
                        updateCmd.ExecuteNonQuery();

                        existingMainImageRel = mainStoredPath;
                        existingMainImagePath = MakeAbsoluteImagePath(mainStoredPath);
                    }

                    MessageBox.Show("Product updated successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    Saved?.Invoke(this, new ProductSavedEventArgs(_editProductId, true));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Canceled?.Invoke(this, EventArgs.Empty);

        // ================================
        // Parsing helpers
        // ================================
        private bool TryParsePrice(string input, out decimal price)
        {
            price = 0m;
            if (string.IsNullOrWhiteSpace(input)) return false;

            input = input.Trim();

            if (decimal.TryParse(input, NumberStyles.Number, CultureInfo.CurrentCulture, out price))
            {
                price = Math.Round(price, 2, MidpointRounding.AwayFromZero);
                return true;
            }

            var alt = input.Replace(',', '.');
            if (decimal.TryParse(alt, NumberStyles.Number, CultureInfo.InvariantCulture, out price))
            {
                price = Math.Round(price, 2, MidpointRounding.AwayFromZero);
                return true;
            }

            var removed = input.Replace(",", "").Replace(" ", "");
            if (decimal.TryParse(removed, NumberStyles.Number, CultureInfo.CurrentCulture, out price))
            {
                price = Math.Round(price, 2, MidpointRounding.AwayFromZero);
                return true;
            }
            return false;
        }

        private void PriceBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (TryParsePrice(PriceBox.Text, out var price))
                PriceBox.Text = price.ToString("N2", CultureInfo.CurrentCulture);
        }

        private void NumberOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
            => e.Handled = !e.Text.All(char.IsDigit);

        private void NumberOnly_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(typeof(string)))
            {
                var text = (string)e.DataObject.GetData(typeof(string))!;
                if (!text.All(char.IsDigit)) e.CancelCommand();
            }
            else e.CancelCommand();
        }

        private void Decimal_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (sender is not TextBox tb) { e.Handled = true; return; }
            char input = e.Text.FirstOrDefault();
            if (!char.IsDigit(input) && input != '.' && input != ',') { e.Handled = true; return; }

            string current = tb.Text ?? "";
            int selStart = tb.SelectionStart;
            int selLen = tb.SelectionLength;
            string newText = current.Remove(selStart, selLen).Insert(selStart, e.Text);

            int sepCount = newText.Count(c => c == '.' || c == ',');
            if (sepCount > 1) { e.Handled = true; return; }

            int idx = newText.IndexOfAny(new[] { '.', ',' });
            if (idx >= 0)
            {
                int decimals = newText.Length - idx - 1;
                if (decimals > 2) { e.Handled = true; return; }
            }

            if (newText.Length == 1 && (newText[0] == '.' || newText[0] == ',')) { e.Handled = true; return; }
            e.Handled = false;
        }

        private void Decimal_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (sender is not TextBox tb) { e.CancelCommand(); return; }
            if (!e.DataObject.GetDataPresent(typeof(string))) { e.CancelCommand(); return; }

            var paste = (string)e.DataObject.GetData(typeof(string))!;
            string current = tb.Text ?? "";
            int selStart = tb.SelectionStart;
            int selLen = tb.SelectionLength;
            string newText = current.Remove(selStart, selLen).Insert(selStart, paste);

            if (!Regex.IsMatch(newText, @"^\d{1,3}([,.\s]\d{3})*([.,]\d{0,2})?$") &&
                !Regex.IsMatch(newText, @"^\d+([.,]\d{0,2})?$"))
            {
                e.CancelCommand();
            }
        }
    }
}

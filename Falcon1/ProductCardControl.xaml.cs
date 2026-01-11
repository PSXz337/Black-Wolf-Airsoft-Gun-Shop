using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Falcon1.Controls
{
    public enum CardMode { Admin, InventoryEdit, User }

    public sealed class ProductItemEventArgs : EventArgs
    {
        public ProductItem Item { get; }
        public ProductItemEventArgs(ProductItem item) => Item = item;
    }

    public sealed class UpdateRequestedEventArgs : EventArgs
    {
        public ProductItem Item { get; }
        public decimal NewPrice { get; }
        public int NewStock { get; }
        public UpdateRequestedEventArgs(ProductItem item, decimal newPrice, int newStock)
        { Item = item; NewPrice = newPrice; NewStock = newStock; }
    }

    public partial class ProductCardControl : UserControl
    {
        public static readonly DependencyProperty ItemProperty =
            DependencyProperty.Register(nameof(Item), typeof(ProductItem),
                typeof(ProductCardControl), new PropertyMetadata(null, OnItemChanged));

        public ProductItem? Item
        {
            get => (ProductItem?)GetValue(ItemProperty);
            set => SetValue(ItemProperty, value);
        }

        public static readonly DependencyProperty ModeProperty =
            DependencyProperty.Register(nameof(Mode), typeof(CardMode),
                typeof(ProductCardControl), new PropertyMetadata(CardMode.User, OnModeChanged));

        public CardMode Mode
        {
            get => (CardMode)GetValue(ModeProperty);
            set => SetValue(ModeProperty, value);
        }

        // ===== Events =====
        public event EventHandler<ProductItemEventArgs>? DeleteRequested;
        public event EventHandler<ProductItemEventArgs>? EditRequested;
        public event EventHandler<UpdateRequestedEventArgs>? UpdateRequested;
        public event EventHandler<ProductItemEventArgs>? AddToCartRequested;

        private string EditPriceText = "";
        private int EditStock = 0;

        public ProductCardControl()
        {
            InitializeComponent();
            Loaded += (_, __) =>
            {
                ApplyMode();
                SyncEditorsFromItem();
            };
        }

        private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var self = (ProductCardControl)d;
            self.SyncEditorsFromItem();
        }

        private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var self = (ProductCardControl)d;
            self.ApplyMode();
        }

        private void ApplyMode()
        {
            if (AdminPanel == null || InventoryPanel == null || UserPanel == null || ReadOnlyInfoPanel == null)
                return;

            AdminPanel.Visibility = Mode == CardMode.Admin ? Visibility.Visible : Visibility.Collapsed;
            InventoryPanel.Visibility = Mode == CardMode.InventoryEdit ? Visibility.Visible : Visibility.Collapsed;
            UserPanel.Visibility = Mode == CardMode.User ? Visibility.Visible : Visibility.Collapsed;

            // ReadOnlyPanel ซ่อนในโหมด User
            ReadOnlyInfoPanel.Visibility = (Mode == CardMode.User)
                ? Visibility.Collapsed : Visibility.Visible;

            if (Mode == CardMode.User)
            {
                int stock = Item?.Stock ?? 0;
                if (stock <= 0)
                {
                    AddBtn.Visibility = Visibility.Collapsed;
                    SoldOutPanel.Visibility = Visibility.Visible;
                }
                else
                {
                    AddBtn.Visibility = Visibility.Visible;
                    SoldOutPanel.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void SyncEditorsFromItem()
        {
            if (Item == null)
            {
                if (PriceBox != null) PriceBox.Text = "";
                if (StockText != null) StockText.Text = "";
                return;
            }

            EditPriceText = Item.Price.ToString("N2", CultureInfo.CurrentCulture);
            EditStock = Item.Stock;

            if (PriceBox != null) PriceBox.Text = EditPriceText;
            if (StockText != null) StockText.Text = EditStock.ToString();

            ApplyMode(); // รีเฟรช SOLD OUT ปุ่ม ฯลฯ
        }

        // ===== ปุ่มฝั่ง Admin =====
        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (Item != null)
                DeleteRequested?.Invoke(this, new ProductItemEventArgs(Item));
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (Item != null)
                EditRequested?.Invoke(this, new ProductItemEventArgs(Item));
        }

        // ===== ปุ่มฝั่ง Inventory =====
        private void Update_Click(object sender, RoutedEventArgs e)
        {
            if (Item == null) return;

            if (!TryParsePrice(EditPriceText, out var newPrice) || newPrice <= 0)
            {
                MessageBox.Show("รูปแบบราคายังไม่ถูกต้อง", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (EditStock < 0)
            {
                MessageBox.Show("สต็อกต้องไม่ติดลบ", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            UpdateRequested?.Invoke(this, new UpdateRequestedEventArgs(Item, newPrice, EditStock));
        }

        private void PriceBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            EditPriceText = PriceBox?.Text ?? "";
        }

        private void IncStock_Click(object sender, RoutedEventArgs e)
        {
            EditStock++;
            if (StockText != null)
                StockText.Text = EditStock.ToString();
        }

        private void DecStock_Click(object sender, RoutedEventArgs e)
        {
            if (EditStock > 0)
                EditStock--;
            if (StockText != null)
                StockText.Text = EditStock.ToString();
        }

        // ===== ปุ่มฝั่ง User =====
        private void AddToCart_Click(object sender, RoutedEventArgs e)
        {
            if (Item != null && Item.Stock > 0)
                AddToCartRequested?.Invoke(this, new ProductItemEventArgs(Item));
        }

        // ===== คลิกการ์ดเปิดรายละเอียด =====
        private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractiveAncestor(e.OriginalSource as DependencyObject))
                return;

            if (Mode != CardMode.User || Item == null)
                return;

            try
            {
                var hostWindow = Window.GetWindow(this);
                if (hostWindow == null) return;

                var detail = FindChild<Detail>(hostWindow);
                detail?.Open(Item.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show("ไม่สามารถเปิดรายละเอียดสินค้าได้:\n" + ex.Message,
                                "Open Detail", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ===== Utils =====
        private bool TryParsePrice(string input, out decimal price)
        {
            input = (input ?? "").Trim();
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

            price = 0;
            return false;
        }

        private static bool IsInteractiveAncestor(DependencyObject? origin)
        {
            while (origin != null)
            {
                if (origin is ButtonBase || origin is TextBox || origin is ComboBox)
                    return true;
                origin = VisualTreeHelper.GetParent(origin);
            }
            return false;
        }

        private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) return t;
                var found = FindChild<T>(child);
                if (found != null) return found;
            }
            return null;
        }

        public void ReleaseImageHandles()
        {
            try
            {
                if (MainImage != null)
                {
                    MainImage.Source = null;
                    MainImage.UpdateLayout();
                }
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            catch { /* เงียบๆ */ }
        }
    }
}

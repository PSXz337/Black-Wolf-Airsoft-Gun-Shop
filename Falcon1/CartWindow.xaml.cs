using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Falcon1.Services;

namespace Falcon1
{
    public partial class CartWindow : Window
    {
        public CartWindow()
        {
            InitializeComponent();

            DataContext = CartService.Instance;
            if (DesignerProperties.GetIsInDesignMode(this)) return;

            ItemsRepeater.ItemsSource = CartService.Instance.Items;
            CartService.Instance.PropertyChanged += (_, __) => UpdatePanels();
            CartService.Instance.Items.CollectionChanged += (_, __) => UpdatePanels();
            UpdatePanels();
        }

        private void UpdatePanels()
        {
            bool empty = CartService.Instance.Items.Count == 0;
            EmptyPanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            ListPanel.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Close();

        private void Inc_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is int pid)
            {
                var item = fe.DataContext as CartItem;
                if (item == null) return;

                if (item.Stock > 0 && item.Quantity >= item.Stock)
                {
                    SetWarn(fe, true);
                    return;
                }
                SetWarn(fe, false);
                CartService.Instance.Increment(pid, 1);
            }
        }

        private void Dec_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is int pid)
            {
                var item = fe.DataContext as CartItem;
                if (item == null) return;

                SetWarn(fe, false);
                CartService.Instance.Decrement(pid, 1);
            }
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.Tag is int pid)
                CartService.Instance.Remove(pid);
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("ล้างตะกร้าทั้งหมด?", "Confirm",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                CartService.Instance.Clear();
        }

        // ====== ปรับให้หน้าตะกร้า "พาไป Payment" อย่างเดียว ======
        private void Checkout_Click(object sender, RoutedEventArgs e)
        {
            if (!CurrentUser.IsLoggedIn)
            {
                MessageBox.Show("กรุณาเข้าสู่ระบบก่อนชำระเงิน", "Warning",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (CartService.Instance.Items.Count == 0)
            {
                MessageBox.Show("ไม่มีสินค้าในตะกร้า", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // เปิดหน้าชำระเงิน (Payment ดูแลการบันทึก/ออกใบเสร็จเอง)
            var pay = new Payment();
            pay.ShowDialog();

            // ถ้าชำระสำเร็จ (Payment เคลียร์ตะกร้าแล้ว) ปิดหน้าตะกร้า
            if (CartService.Instance.Items.Count == 0)
                Close();
        }
        // ===========================================================

        // ===== Helpers: แสดง/ซ่อนข้อความแดงเฉพาะแถว =====
        private void SetWarn(FrameworkElement fromSender, bool on)
        {
            var rowRoot = GetRowRoot(fromSender);
            var warn = FindChild<TextBlock>(rowRoot, "WarnText");
            if (warn != null) warn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        private FrameworkElement? GetRowRoot(FrameworkElement fe)
        {
            DependencyObject? cur = fe;
            while (cur != null && cur is not ContentPresenter)
                cur = VisualTreeHelper.GetParent(cur);
            return cur as FrameworkElement;
        }

        private T? FindChild<T>(DependencyObject? parent, string name) where T : FrameworkElement
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t && t.Name == name) return t;
                var found = FindChild<T>(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}

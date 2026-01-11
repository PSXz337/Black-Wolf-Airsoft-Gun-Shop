using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Falcon1.Controls;

namespace Falcon1
{
    // คง interface เดิม (กันกระทบไฟล์เก่า)
    public interface ISearchConsumer
    {
        void OnSearch(string query);
    }

    public partial class Main : Window
    {
        private UIElement? _currentView;

        // ===== เพิ่ม: จำหน้าก่อนสลับไป Search และ reuse instance =====
        private UIElement? _lastControlBeforeSearch = null;
        private Falcon1.Controls.Search? _searchInstance = null;

        // ===== เพิ่ม: debounce สำหรับ TextChanged ช่องค้นหา =====
        private readonly DispatcherTimer _typeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };

        public Main()
        {
            InitializeComponent();

            // ให้ปุ่มตะกร้าชี้มาที่ CartService.Instance (สำหรับ badge)
            CartButton.Tag = CartService.Instance;

            // เริ่มตาม flow เดิมของคุณ: ไปหน้า Home
            ShowHome();

            // Ctrl+F โฟกัสช่องค้นหา
            var gesture = new KeyGesture(Key.F, ModifierKeys.Control);
            var cmd = new RoutedUICommand("FocusSearch", "FocusSearch", typeof(Main),
                new InputGestureCollection { gesture });
            CommandBindings.Add(new CommandBinding(cmd, (_, __) => SearchTextBox?.Focus()));
            InputBindings.Add(new KeyBinding(cmd, gesture));

            // Debug hit-test (ช่วยดูว่าเมาส์คลิกโดนเลเยอร์ไหน)
            this.PreviewMouseDown += (s, e) =>
            {
                var p = e.GetPosition(this);
                var hit = this.InputHitTest(p) as DependencyObject;
                var chain = new List<string>();
                var cur = hit;
                while (cur != null)
                {
                    var name = (cur as FrameworkElement)?.Name;
                    chain.Add($"{cur.GetType().Name}" + (string.IsNullOrEmpty(name) ? "" : $"#{name}"));
                    if (cur == this) break;
                    cur = VisualTreeHelper.GetParent(cur);
                }
                Debug.WriteLine("HIT: " + string.Join(" -> ", chain));
            };

            // hook debounce ให้ TextChanged เรียกสลับหน้าแบบเรียลไทม์
            _typeTimer.Tick += (_, __) =>
            {
                _typeTimer.Stop();
                NavigateForQuery((SearchTextBox?.Text ?? string.Empty).Trim());
            };
        }

        // ===== โฮสต์คอนเทนต์หลัก =====
        public void ShowControl(UIElement view)
        {
            _currentView = view;
            Panel panel = MainHost;
            panel.Children.Clear();
            panel.Children.Add(view);
        }

        public void ShowHome()
        {
            ShowControl(new HomeControl());
            if (SearchTextBox != null) SearchTextBox.Text = string.Empty;
        }

        private void LogoBtn_Click(object sender, RoutedEventArgs e) => ShowHome();
        private void MenuHome_Click(object sender, MouseButtonEventArgs e) => ShowHome();

        // ====== Product (สินค้ารวม) ======
        private void MenuProduct_Click(object sender, MouseButtonEventArgs e)
        {
            ShowControl(new AllProductsControl());
        }

        // ====== About Us ======
        private void MenuAbout_Click(object sender, MouseButtonEventArgs e)
        {
            ShowControl(new AboutControl());
        }

        private void CartButton_Click(object sender, RoutedEventArgs e)
        {
            new CartWindow { Owner = this }.ShowDialog();
        }

        private void OrderButton_Click(object sender, RoutedEventArgs e)
        {
            new Purchased { Owner = this }.ShowDialog();
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            // 1) เคลียร์สถานะผู้ใช้ (ถ้ามีคลาส CurrentUser)
            try
            {
                CurrentUser.Id = 0;
                CurrentUser.Username = string.Empty;
                CurrentUser.Role = string.Empty;
            }
            catch { /* ถ้าไม่มี CurrentUser ก็ข้าม */ }

            // 2) เคลียร์ตะกร้า (กัน state ค้าง)
            try { CartService.Instance.Clear(); } catch { }

            // 3) เปิด LoginWindow เป็นหน้าหลักใหม่ แล้วปิด Main
            var login = new LoginWindow
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };

            var app = Application.Current;
            if (app != null)
                app.MainWindow = login;

            login.Show();
            this.Close();
        }

        private void UserButton_Click(object sender, RoutedEventArgs e)
        {
            var win = new UserInfoWindow { Owner = this };
            win.ShowDialog();
        }

        private void SearchPill_MouseDown(object sender, MouseButtonEventArgs e)
        {
            SearchTextBox?.Focus();
            e.Handled = true;
        }

        // ====== เรียลไทม์ด้วย TextChanged → debounce 150ms ======
        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _typeTimer.Stop();
            _typeTimer.Start();
        }

        // Enter → ยิงทันที, Esc → ล้างและ “กลับหน้าเดิมก่อน Search”
        private void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _typeTimer.Stop();
                NavigateForQuery((SearchTextBox?.Text ?? string.Empty).Trim());
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _typeTimer.Stop();
                if (SearchTextBox != null) SearchTextBox.Text = string.Empty;
                NavigateForQuery(string.Empty); // ว่าง → คืนหน้าก่อน Search
                e.Handled = true;
            }
        }

        // ====== ตัวสลับหน้า ตามกติกาใหม่ ======
        // มีคำค้น → ไปหน้า Search (reuse instance), ไม่มีคำค้น → กลับไปหน้า "ก่อนเข้าหน้า Search"
        private void NavigateForQuery(string q)
        {
            q = (q ?? string.Empty).Trim();

            // เตรียม instance หน้า Search ครั้งแรก
            _searchInstance ??= new Falcon1.Controls.Search();

            if (string.IsNullOrEmpty(q))
            {
                // === ว่าง: กลับไป control เดิมก่อนเข้าหน้า Search ===
                if (_lastControlBeforeSearch != null)
                {
                    ShowControl(_lastControlBeforeSearch);
                    _lastControlBeforeSearch = null; // เคลียร์หลัง restore
                }
                else
                {
                    // ไม่มีของเดิมให้กลับ (เช่นเปิดแอปครั้งแรกแล้วลบ) → fallback เป็น Home
                    ShowHome();
                }
            }
            else
            {
                // === มีคำค้น: ไปหน้า Search ===
                var current = CurrentContent();
                if (!ReferenceEquals(current, _searchInstance))
                {
                    // จดจำหน้าปัจจุบันไว้ก่อนเปลี่ยน
                    _lastControlBeforeSearch = current;
                    ShowControl(_searchInstance);
                }

                _searchInstance.OnExternalQuery(q);
            }

            // คงโฟกัสไว้ที่ช่องค้นหา
            Keyboard.Focus(SearchTextBox);
        }

        private UIElement? CurrentContent()
        {
            return MainHost.Children.Count > 0 ? MainHost.Children[0] : null;
        }

        // ====== (ของเดิม) RouteSearch ถ้าคุณมีที่อื่นเรียก — คงไว้ ไม่แตะ ======
        private void RouteSearch(string q)
        {
            q = (q ?? string.Empty).Trim();

            var view = new Falcon1.Controls.Search();
            ShowControl(view);
            view.Loaded += (_, __) => view.OnExternalQuery(q);
        }
    }
}

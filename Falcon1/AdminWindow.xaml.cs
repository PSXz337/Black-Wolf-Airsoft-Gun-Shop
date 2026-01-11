using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Falcon1.Controls;

namespace Falcon1
{
    public partial class AdminWindow : Window
    {
        private UIElement? _currentView;

        // เก็บ instance ของหน้า Manage ล่าสุด เพื่อสลับกลับได้ไว
        private Management? _manage;

        public AdminWindow()
        {
            InitializeComponent();
            ShowSummary();
        }

        // ======================== GENERAL ========================
        private void ShowControl(UIElement view)
        {
            _currentView = view;
            MainHost.Children.Clear();
            MainHost.Children.Add(view);
        }

        // ======================== SUMMARY ========================
        private void ShowSummary()
        {
            ShowControl(new Summary());
        }

        // ======================== ADD PRODUCT ========================
        private void ShowAddProduct()
        {
            var add = new AddEditProductControl();

            add.Canceled += (s, e) => ShowSummary();

            add.Saved += (s, e) =>
            {
                MessageBox.Show("Saved!", "Success",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                ShowSummary();
            };

            ShowControl(add);
        }

        // ======================== MANAGE PRODUCTS ========================
        private async Task ShowManageAsync()
        {
            _manage = new Management();

            // เมื่อกด Edit บนการ์ด ให้สลับไปหน้าแก้ไข (EditProductHost)
            _manage.EditRequested += (_, e) => ShowEdit(e.Item);

            ShowControl(_manage);

            try
            {
                await _manage.LoadPageAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show("โหลดรายการไม่สำเร็จ:\n" + ex.Message,
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ======================== EDIT (INLINE CONTROL) ========================
        private void ShowEdit(ProductItem item)
        {
            var editorHost = new Falcon1.Controls.EditProductHost(item);

            // เมื่อบันทึกสำเร็จหรือยกเลิก -> กลับไปหน้า Manage และรีเฟรช
            editorHost.Saved += async (_, __) => { await ReturnToManageAndRefreshAsync(); };
            editorHost.Canceled += async (_, __) => { await ReturnToManageAndRefreshAsync(); };

            ShowControl(editorHost);
        }

        private async Task ReturnToManageAndRefreshAsync()
        {
            if (_manage == null)
            {
                await ShowManageAsync(); // ยังไม่มี ก็สร้างใหม่พร้อมโหลด
                return;
            }

            ShowControl(_manage); // แสดง instance เดิม
            try
            {
                await _manage.LoadPageAsync(); // รีเฟรชให้เห็นผลล่าสุด
            }
            catch (Exception ex)
            {
                MessageBox.Show("รีเฟรชรายการไม่สำเร็จ:\n" + ex.Message,
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ======================== REPORT (ใหม่) ========================
        private void ShowReport()
        {
            var report = new Adcont.Report();
            ShowControl(report);
        }

        // ======================== ORDER / PAYMENT REVIEW ========================
        private void ShowPaymentReview()
        {
            ShowControl(new PaymentReview());
        }

        // ======================== SIDEMENU ========================
        private void OpenMenu_Click(object sender, RoutedEventArgs e)
        {
            SidePanel.DisplayName = string.IsNullOrWhiteSpace(CurrentUser.Username)
                ? "Current User" : CurrentUser.Username;

            SidePanel.Role = string.IsNullOrWhiteSpace(CurrentUser.Role)
                ? "Admin" : CurrentUser.Role;

            SidePanel.Open();
        }

        private async void SidePanel_MenuClicked(object sender, string key)
        {
            switch ((key ?? string.Empty).ToLowerInvariant())
            {
                case "main":
                case "dashboard":
                    ShowSummary();
                    break;

                case "add product":
                    ShowAddProduct();
                    break;

                case "manage":
                case "manage product":
                    await ShowManageAsync();
                    break;

                case "order":
                case "orders":
                    ShowPaymentReview();
                    break;

                case "report":
                case "reports":
                    ShowReport();
                    break;

                case "logout":
                    DoLogout();
                    break;

                default:
                    SetText("Unknown Page");
                    break;
            }

            try { SidePanel.Close(); } catch { }
        }

        // ======================== UTILITIES ========================
        private void SetText(string text)
        {
            ShowControl(new TextBlock
            {
                Text = text,
                FontSize = 32,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        private void DoLogout()
        {
            CurrentUser.Reset();
            new LoginWindow().Show();
            Close();
        }
    }
}

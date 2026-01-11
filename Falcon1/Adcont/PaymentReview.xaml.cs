using System;
using System.Data;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Falcon1.Services;

namespace Falcon1
{
    public partial class PaymentReview : UserControl
    {
        private int _selectedOrderId = 0;

        public PaymentReview()
        {
            InitializeComponent();

            Loaded += async (_, __) => await RefreshAsync();
            PendingGrid.SelectionChanged += (_, __) => OnSelectionChanged();

            BtnApprove.Click += async (_, __) => await ApproveAsync();
            BtnReject.Click += async (_, __) => await RejectAsync();
        }

        private async Task RefreshAsync()
        {
            try
            {
                var dt = await OrderService.GetPendingPaymentsAsync();
                PendingGrid.ItemsSource = dt.DefaultView;

                _selectedOrderId = 0;
                SlipPreview.Source = null;
                CardSubtitle.Text = "Select an order on the left to preview its slip.";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to load review queue.\n" + ex.Message,
                                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnSelectionChanged()
        {
            var row = PendingGrid.SelectedItem as DataRowView;
            if (row == null)
            {
                _selectedOrderId = 0;
                SlipPreview.Source = null;
                CardSubtitle.Text = "Select an order on the left to preview its slip.";
                return;
            }

            _selectedOrderId = Convert.ToInt32(row["order_id"]);
            var rel = Convert.ToString(row["slip_path"]) ?? string.Empty;

            // โหลดรูป
            try
            {
                SlipPreview.Source = null;

                if (string.IsNullOrWhiteSpace(rel))
                {
                    CardSubtitle.Text = "This order has no slip file.";
                    return;
                }

                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                var abs = Path.GetFullPath(Path.Combine(baseDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!File.Exists(abs))
                {
                    CardSubtitle.Text = "Slip file not found.";
                    return;
                }

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad; // ไม่ล็อกไฟล์
                bmp.UriSource = new Uri(abs, UriKind.Absolute);
                bmp.EndInit();

                SlipPreview.Source = bmp;
                CardSubtitle.Text = System.IO.Path.GetFileName(abs);
            }
            catch
            {
                SlipPreview.Source = null;
                CardSubtitle.Text = "Cannot preview this file.";
            }
        }

        private async Task ApproveAsync()
        {
            if (_selectedOrderId <= 0)
            {
                MessageBox.Show("Please select an order first.", "Info",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var ok = await OrderService.ApprovePaymentAsync(_selectedOrderId);
                MessageBox.Show(ok ? "Approved." : "Approve failed.",
                                ok ? "Success" : "Failed",
                                MessageBoxButton.OK,
                                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Approve failed.\n" + ex.Message, "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task RejectAsync()
        {
            if (_selectedOrderId <= 0)
            {
                MessageBox.Show("Please select an order first.", "Info",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                "Reject this payment? Stock will be restored for this order.",
                "Confirm Rejection",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var ok = await OrderService.RejectPaymentAsync(_selectedOrderId);
                MessageBox.Show(ok ? "Rejected." : "Reject failed.",
                                ok ? "Success" : "Failed",
                                MessageBoxButton.OK,
                                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Reject failed.\n" + ex.Message, "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}

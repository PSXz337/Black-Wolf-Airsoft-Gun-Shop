using System;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Falcon1.Controls
{
    public partial class SearchBar : UserControl
    {
        public event Action<string>? SearchCommitted;

        // Debounce สั้น ๆ ให้ลื่นมือ
        private readonly DispatcherTimer _debounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };

        public SearchBar()
        {
            InitializeComponent();
            _debounceTimer.Tick += (_, __) => { _debounceTimer.Stop(); Commit(); };
            Unloaded += (_, __) => _debounceTimer.Stop();
        }

        public string Query => (SearchBox.Text ?? string.Empty).Trim();

        public void Clear()
        {
            _debounceTimer.Stop();
            SearchBox.Text = string.Empty;
            // ยิงค่าว่าง -> หน้าแม่สลับกลับ All
            SearchCommitted?.Invoke(string.Empty);
        }

        private void Commit()
        {
            // ยิงเสมอ (รวมค่าว่าง) แล้วให้หน้าแม่ตัดสินใจสลับหน้า
            SearchCommitted?.Invoke(Query);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _debounceTimer.Stop();
            _debounceTimer.Start(); // หยุดพิมพ์ครบ interval ค่อยยิง
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _debounceTimer.Stop();
                Commit();       // Enter = ยิงทันที
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Clear();        // Esc = ล้าง + ยิงค่าว่าง
                e.Handled = true;
            }
        }

        private void ClearButton_Click(object sender, System.Windows.RoutedEventArgs e) => Clear();
    }
}

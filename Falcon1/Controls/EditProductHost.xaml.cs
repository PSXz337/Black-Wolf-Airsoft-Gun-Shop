using System;
using System.Windows;
using System.Windows.Controls;

namespace Falcon1.Controls
{
    /// <summary>
    /// Host เบาๆ สำหรับใช้ AddEditProductControl ในหน้า Admin เดียวกัน
    /// - รองรับโหมดแก้ไข (LoadItem)
    /// - เด้งอีเวนต์ Canceled / Saved ให้ชั้นบน (AdminWindow) ไปรับต่อ
    /// </summary>
    public partial class EditProductHost : UserControl
    {
        public event EventHandler? Canceled;
        public event EventHandler? Saved;

        private ProductItem? _item;

        public EditProductHost()
        {
            InitializeComponent();
            HookChildEvents();
        }

        /// <summary>
        /// สร้างแล้วโหลดสินค้าที่จะใช้แก้ไขทันที
        /// </summary>
        public EditProductHost(ProductItem item) : this()
        {
            LoadItem(item);
        }

        /// <summary>
        /// โหลดสินค้าที่ต้องการแก้ไขเข้า AddEditProductControl
        /// </summary>
        public void LoadItem(ProductItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            _item = item;

            // ใช้เมธอดเดิมของ AddEditProductControl
            // ที่โปรเจกต์มีอยู่แล้ว (รองรับ Edit mode)
            Editor.LoadForEdit(_item);
        }

        // =========================================================
        // wire อีเวนต์จาก AddEditProductControl → bubble ขึ้นไป
        // =========================================================
        private void HookChildEvents()
        {
            // เมื่อกดยกเลิกในหน้าแก้ไข
            Editor.Canceled += (_, __) =>
            {
                try
                {
                    Canceled?.Invoke(this, EventArgs.Empty);
                }
                catch { /* เงียบไว้ */ }
            };

            // เมื่อบันทึกสำเร็จในหน้าแก้ไข
            Editor.Saved += (_, __) =>
            {
                try
                {
                    Saved?.Invoke(this, EventArgs.Empty);
                }
                catch { /* เงียบไว้ */ }
            };
        }
    }
}

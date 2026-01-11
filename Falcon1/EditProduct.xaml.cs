using System;
using System.Windows;
using Falcon1.Controls;

namespace Falcon1
{
    public partial class EditProduct : Window
    {
        private readonly ProductItem _product;

        // ✅ ตัว constructor สำหรับเปิดแก้ไขสินค้า
        public EditProduct(ProductItem item)
        {
            InitializeComponent();

            if (item == null)
                throw new ArgumentNullException(nameof(item));

            _product = item;

            // ตั้งชื่อ title บน title bar เฉย ๆ (ไม่แสดงใน UI)
            this.Title = $"Edit Product — ID: {_product.Id} | {_product.Name}";

            // โหลดข้อมูลเข้า control เดิม (AddEditProductControl)
            Editor.LoadForEdit(_product);

            // ฟังอีเวนต์จาก control เดิม
            Editor.Saved += (_, __) =>
            {
                TryClose(true);  // ✅ เมื่อบันทึกสำเร็จ ปิดหน้าต่างพร้อม DialogResult = true
            };

            Editor.Canceled += (_, __) =>
            {
                TryClose(false); // ✅ เมื่อกดยกเลิก ปิดหน้าต่างโดยไม่รีเฟรช
            };
        }

        // เผื่อกรณีเปิดใน Designer (เช่นตอนดู Preview ใน Visual Studio)
        public EditProduct() : this(new ProductItem { Id = 0, Name = "(Design time)" })
        {
        }

        // ปิดหน้าต่างพร้อมคืนค่า DialogResult
        private void TryClose(bool dialogResult)
        {
            try
            {
                this.DialogResult = dialogResult;
            }
            catch
            {
                // ถ้าเป็น modeless window จะ set ไม่ได้ ก็แค่ปิดเฉย ๆ
            }

            this.Close();
        }
    }
}

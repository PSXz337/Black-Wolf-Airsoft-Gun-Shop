using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;

namespace Falcon1
{
    /// <summary>
    /// ระบบตะกร้าสินค้า (Hybrid Version)
    /// รองรับทั้ง Detail.xaml.cs และ CartWindow.xaml.cs โดยไม่พังกันเอง
    /// </summary>
    public class CartService : INotifyPropertyChanged
    {
        // === Singleton ===
        private static readonly Lazy<CartService> _lazy = new(() => new CartService());
        public static CartService Instance => _lazy.Value;

        // === Properties ===
        public ObservableCollection<CartItem> Items { get; } = new();

        public int TotalQuantity => Items.Sum(i => i.Quantity);
        public decimal Subtotal => Items.Sum(i => i.LineTotal);

        public event PropertyChangedEventHandler? PropertyChanged;

        // === Constructor ===
        private CartService()
        {
            Items.CollectionChanged += (_, __) => NotifyTotals();
        }

        // === Utils ===
        private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));

        private void NotifyTotals()
        {
            OnPropertyChanged(nameof(TotalQuantity));
            OnPropertyChanged(nameof(Subtotal));
        }

        private void OnPropertyChanged(string name)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        // =====================================================
        // 🧩 CORE METHODS (รองรับทั้งหน้ารายละเอียด & หน้าตะกร้า)
        // =====================================================

        /// <summary>
        /// เพิ่มสินค้าใหม่ หรือเพิ่มจำนวนในรายการที่มีอยู่ (คุมสต็อก)
        /// </summary>
        public void Add(ProductItem product, int qty = 1)
        {
            if (product == null || qty <= 0) return;

            var existing = Items.FirstOrDefault(i => i.ProductId == product.Id);
            int stock = Math.Max(0, product.Stock);

            // ถ้าไม่มีในตะกร้า → เพิ่มใหม่
            if (existing == null)
            {
                int newQty = Clamp(qty, 1, stock);
                if (newQty > 0)
                    Items.Add(new CartItem(product, newQty));
            }
            else
            {
                int newQty = Clamp(existing.Quantity + qty, 0, stock);
                existing.Quantity = newQty;
                if (existing.Quantity == 0)
                    Items.Remove(existing);
            }

            NotifyTotals();
        }

        /// <summary>
        /// ใช้โดยหน้า Detail เพื่อคำนวณว่ายังเพิ่มได้อีกกี่ชิ้น (stock - qty ในตะกร้า)
        /// </summary>
        public int GetRemainingToAdd(int productId, int stock)
        {
            var existing = Items.FirstOrDefault(i => i.ProductId == productId);
            int used = existing?.Quantity ?? 0;
            int remain = stock - used;
            if (remain < 0) remain = 0;
            return remain;
        }

        /// <summary>
        /// อัปเดตจำนวนแบบกำหนดตรง (ใช้ในอนาคต)
        /// </summary>
        public void UpdateQuantity(int productId, int newQty)
        {
            var it = Items.FirstOrDefault(i => i.ProductId == productId);
            if (it == null) return;

            int maxAllow = Math.Max(0, it.Stock);
            it.Quantity = Clamp(newQty, 0, maxAllow);
            if (it.Quantity == 0)
                Items.Remove(it);

            NotifyTotals();
        }

        /// <summary>
        /// เพิ่มจำนวน (+step) — ใช้โดย CartWindow
        /// </summary>
        public void Increment(int productId, int step = 1)
        {
            var it = Items.FirstOrDefault(i => i.ProductId == productId);
            if (it == null) return;
            if (step <= 0) step = 1;

            int maxAllow = Math.Max(0, it.Stock);
            it.Quantity = Clamp(it.Quantity + step, 0, maxAllow);

            // ถ้าเกิน stock → ตัดเหลือ stock
            if (it.Quantity > it.Stock)
                it.Quantity = it.Stock;

            NotifyTotals();
        }

        /// <summary>
        /// ลดจำนวน (–step) — ใช้โดย CartWindow
        /// </summary>
        public void Decrement(int productId, int step = 1)
        {
            var it = Items.FirstOrDefault(i => i.ProductId == productId);
            if (it == null) return;
            if (step <= 0) step = 1;

            it.Quantity = Clamp(it.Quantity - step, 0, Math.Max(0, it.Stock));
            if (it.Quantity == 0)
                Items.Remove(it);

            NotifyTotals();
        }

        /// <summary>
        /// ลบรายการออกจากตะกร้า
        /// </summary>
        public void Remove(int productId)
        {
            var it = Items.FirstOrDefault(i => i.ProductId == productId);
            if (it != null)
                Items.Remove(it);

            NotifyTotals();
        }

        /// <summary>
        /// ล้างตะกร้าทั้งหมด
        /// </summary>
        public void Clear()
        {
            Items.Clear();
            NotifyTotals();
        }
    }
}

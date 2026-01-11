using System;
using System.ComponentModel;

namespace Falcon1
{
    public class CartItem : INotifyPropertyChanged
    {
        public int ProductId { get; }
        public string Name { get; }
        public string Category { get; }
        public string SubCategory { get; }
        public decimal Price { get; }
        public string MainImagePath { get; }
        public int Stock { get; }   // ✅ ใช้คุมเพดานจำนวน

        private int _quantity;
        public int Quantity
        {
            get => _quantity;
            set
            {
                int newVal = Math.Max(0, Math.Min(Stock, value));
                if (_quantity != newVal)
                {
                    _quantity = newVal;
                    OnPropertyChanged(nameof(Quantity));
                    OnPropertyChanged(nameof(LineTotal));
                }
            }
        }

        public decimal LineTotal => Math.Round(Price * Quantity, 2, MidpointRounding.AwayFromZero);

        public CartItem(ProductItem product, int qty = 1)
        {
            if (product == null) throw new ArgumentNullException(nameof(product));
            ProductId = product.Id;
            Name = product.Name ?? string.Empty;
            Category = product.Category ?? string.Empty;
            SubCategory = product.SubCategory ?? string.Empty;
            Price = product.Price;
            MainImagePath = product.MainImagePath ?? string.Empty;
            Stock = Math.Max(0, product.Stock);  // ✅ เก็บสต็อกไว้

            Quantity = Math.Max(1, Math.Min(Stock, qty));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

using System;
using System.ComponentModel;

namespace Falcon1
{
    public class ProductItem : INotifyPropertyChanged
    {
        private int _id;
        private string _name = string.Empty;
        private string _category = string.Empty;
        private string _subCategory = string.Empty;
        private string _description = string.Empty;   // ✅ เพิ่ม Description
        private decimal _price;
        private int _stock;
        private string _mainImagePath = string.Empty;
        private DateTime _createdAt;

        public int Id
        {
            get => _id;
            set { if (value != _id) { _id = value; OnPropertyChanged(nameof(Id)); } }
        }

        public string Name
        {
            get => _name;
            set { if (value != _name) { _name = value; OnPropertyChanged(nameof(Name)); } }
        }

        public string Category
        {
            get => _category;
            set { if (value != _category) { _category = value; OnPropertyChanged(nameof(Category)); } }
        }

        public string SubCategory
        {
            get => _subCategory;
            set { if (value != _subCategory) { _subCategory = value; OnPropertyChanged(nameof(SubCategory)); } }
        }

        public string Description   // ✅ ใหม่
        {
            get => _description;
            set { if (value != _description) { _description = value; OnPropertyChanged(nameof(Description)); } }
        }

        public decimal Price
        {
            get => _price;
            set { if (value != _price) { _price = value; OnPropertyChanged(nameof(Price)); } }
        }

        public int Stock
        {
            get => _stock;
            set { if (value != _stock) { _stock = value; OnPropertyChanged(nameof(Stock)); } }
        }

        public string MainImagePath
        {
            get => _mainImagePath;
            set { if (value != _mainImagePath) { _mainImagePath = value; OnPropertyChanged(nameof(MainImagePath)); } }
        }

        public DateTime CreatedAt
        {
            get => _createdAt;
            set { if (value != _createdAt) { _createdAt = value; OnPropertyChanged(nameof(CreatedAt)); } }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

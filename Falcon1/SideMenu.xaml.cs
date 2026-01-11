using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Falcon1
{
    public partial class SideMenu : UserControl
    {
        public event EventHandler<string>? MenuClicked;
        public event EventHandler? RequestClose;

        public SideMenu()
        {
            InitializeComponent();
            DisplayName = "Current User";
            Role = "Admin";
        }

        public static readonly DependencyProperty DisplayNameProperty =
            DependencyProperty.Register(nameof(DisplayName), typeof(string), typeof(SideMenu), new PropertyMetadata("User"));
        public string DisplayName
        {
            get => (string)GetValue(DisplayNameProperty);
            set => SetValue(DisplayNameProperty, value);
        }

        public static readonly DependencyProperty RoleProperty =
            DependencyProperty.Register(nameof(Role), typeof(string), typeof(SideMenu), new PropertyMetadata("Role"));
        public string Role
        {
            get => (string)GetValue(RoleProperty);
            set => SetValue(RoleProperty, value);
        }

        public void Open()
        {
            Visibility = Visibility.Visible;
            BeginStoryboard((Storyboard)Resources["OpenAnim"]);
        }

        public void Close()
        {
            var sb = (Storyboard)Resources["CloseAnim"];
            sb.Completed += (_, __) =>
            {
                Visibility = Visibility.Collapsed;
                RequestClose?.Invoke(this, EventArgs.Empty);
            };
            BeginStoryboard(sb);
        }

        private void Menu_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Content is string text)
                MenuClicked?.Invoke(this, text);
            Close();
        }

        private void Overlay_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            Close();
        }
    }
}

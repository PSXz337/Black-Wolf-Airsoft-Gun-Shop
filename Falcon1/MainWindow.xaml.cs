using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace Falcon1
{
    public partial class MainWindow : Window
    {
        private readonly string _role;
        private readonly string _user;

        public MainWindow(string role, string user)
        {
            InitializeComponent();
            _role = role;
            _user = user;
            WelcomeText.Text = "Welcome, " + _user;
            RoleText.Text = "Role: " + _role;
        }

        private void SignOut_Click(object sender, RoutedEventArgs e)
        {
            new LoginWindow().Show();
            Close();
        }
    }
}
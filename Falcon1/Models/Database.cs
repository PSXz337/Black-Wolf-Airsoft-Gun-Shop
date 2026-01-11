using MySql.Data.MySqlClient;

namespace Falcon1.Models
{
    public static class Database
    {
        private static readonly string connectionString =
            "server=localhost;user=root;password=;database=gunshopdb;";

        public static MySqlConnection GetConnection()
        {
            return new MySqlConnection(connectionString);
        }
    }
}

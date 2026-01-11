using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using MySql.Data.MySqlClient;

namespace Falcon1
{
    public partial class Summary : UserControl
    {
        private const string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        private readonly CultureInfo th = new("th-TH");

        // ค่าควบคุมกราฟ
        private const int PLOT_HEIGHT = 220;
        private const int MIN_BAR = 16;
        private const decimal HEADROOM = 0.15m;

        // ใช้ค่านี้เสมอสำหรับการสรุปยอด (เอาเฉพาะที่ “จ่ายแล้ว”)
        private const string Paid = "PAID";

        public Summary()
        {
            InitializeComponent();

            Loaded += (_, __) =>
            {
                // ตั้งชื่อผู้ใช้บนแผงต้อนรับ (กัน null ไว้ให้)
                try
                {
                    var name = string.IsNullOrWhiteSpace(CurrentUser.Username)
                        ? "Guest" : CurrentUser.Username;
                    if (WelcomeName != null) WelcomeName.Text = name;
                }
                catch { /* ignore */ }

                using (var conn = Open())
                {
                    BindKpis(conn);
                    BindChart7Days(conn);
                }
            };
        }

        // ================= KPI =================
        private void BindKpis(MySqlConnection conn)
        {
            var k = GetKpis(conn);
            TotalRevenueText.Text = $"{k.RevenueAll:N2} THB";
            TotalOrderText.Text = $"{k.OrdersAll:N0} order";
            TotalCustomerText.Text = $"{k.Customers:N0} user";
            TotalProductText.Text = $"{k.Products:N0} product";

            TodayRevenueText.Text = $"{SumToday(conn):N2} THB";
            WeekRevenueText.Text = $"{SumThisWeek(conn):N2} THB";
            MonthRevenueText.Text = $"{SumThisMonth(conn):N2} THB";
            YearRevenueText.Text = $"{SumThisYear(conn):N2} THB";
        }

        // ================= CHART =================
        private void BindChart7Days(MySqlConnection conn)
        {
            var points = GetSalesLastNDays(conn, 7);

            decimal max = points.Max(p => p.Total);
            if (max <= 0) max = 1;

            var withHeadroom = max * (1m + HEADROOM);
            decimal scaleMax = NiceMax(withHeadroom);

            // เส้นกริด/แกน Y (5 ระดับ)
            var ticks = new List<TickMark>();
            int tickCount = 5;
            for (int i = 0; i < tickCount; i++)
            {
                decimal tv = (scaleMax * i) / (tickCount - 1);
                double y = (1.0 - (double)(tv / scaleMax)) * PLOT_HEIGHT;

                ticks.Add(new TickMark
                {
                    Label = tv.ToString("N0", th),
                    Y = y,
                    YLabel = y - 8,
                    Value = tv
                });
            }
            GridLines.ItemsSource = ticks;
            YAxisLabels.ItemsSource = ticks;

            // สร้างแท่ง
            var items = points.Select(p =>
            {
                int h = 0;
                if (p.Total > 0)
                {
                    h = (int)Math.Round((double)(p.Total / scaleMax) * PLOT_HEIGHT);
                    if (h < MIN_BAR) h = MIN_BAR;
                }
                return new BarItem
                {
                    Label = p.Date.ToString("dd/MM", th),
                    Value = p.Total,
                    Height = h,
                    ShowValue = p.Total > 0
                };
            }).ToList();

            Chart7Days.ItemsSource = items;
            Chart7DaysMaxHint.Text = $"Peak: {max:N2} THB";
        }

        // ================= DATA ACCESS =================
        private MySqlConnection Open()
        {
            var c = new MySqlConnection(ConnStr);
            c.Open();
            return c;
        }

        private Kpis GetKpis(MySqlConnection conn)
        {
            const string sql = @"
                SELECT
                  IFNULL(SUM(CASE WHEN o.status = @paid THEN o.subtotal END),0) AS revenue,
                  COUNT(CASE WHEN o.status = @paid THEN 1 END) AS orders
                FROM orders o;";
            decimal rev = 0;
            int orders = 0;
            using (var cmd = new MySqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@paid", Paid);
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    rev = r.IsDBNull(0) ? 0 : r.GetDecimal(0);
                    orders = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                }
            }

            int customers = ExecuteScalarInt(conn, "SELECT COUNT(*) FROM users;");
            int products = ExecuteScalarInt(conn, "SELECT COUNT(*) FROM products;");

            return new Kpis
            {
                RevenueAll = rev,
                OrdersAll = orders,
                Customers = customers,
                Products = products
            };
        }

        private decimal ExecuteScalarDecimal(MySqlConnection conn, string sql)
        {
            using var cmd = new MySqlCommand(sql, conn);
            var o = cmd.ExecuteScalar();
            return o == null ? 0 : Convert.ToDecimal(o);
        }

        private int ExecuteScalarInt(MySqlConnection conn, string sql)
        {
            using var cmd = new MySqlCommand(sql, conn);
            var o = cmd.ExecuteScalar();
            return o == null ? 0 : Convert.ToInt32(o);
        }

        private decimal SumToday(MySqlConnection conn)
        {
            const string sql = @"
                SELECT IFNULL(SUM(subtotal),0)
                FROM orders
                WHERE status = 'PAID'
                  AND DATE(created_at) = CURDATE();";
            return ExecuteScalarDecimal(conn, sql);
        }

        private decimal SumThisWeek(MySqlConnection conn)
        {
            const string sql = @"
                SELECT IFNULL(SUM(subtotal),0)
                FROM orders
                WHERE status = 'PAID'
                  AND YEARWEEK(created_at,1) = YEARWEEK(CURDATE(),1);";
            return ExecuteScalarDecimal(conn, sql);
        }

        private decimal SumThisMonth(MySqlConnection conn)
        {
            const string sql = @"
                SELECT IFNULL(SUM(subtotal),0)
                FROM orders
                WHERE status = 'PAID'
                  AND YEAR(created_at)=YEAR(CURDATE())
                  AND MONTH(created_at)=MONTH(CURDATE());";
            return ExecuteScalarDecimal(conn, sql);
        }

        private decimal SumThisYear(MySqlConnection conn)
        {
            const string sql = @"
                SELECT IFNULL(SUM(subtotal),0)
                FROM orders
                WHERE status = 'PAID'
                  AND YEAR(created_at)=YEAR(CURDATE());";
            return ExecuteScalarDecimal(conn, sql);
        }

        private List<SalesPoint> GetSalesLastNDays(MySqlConnection conn, int days)
        {
            var start = DateTime.Today.AddDays(-(days - 1));
            var map = new Dictionary<DateTime, decimal>();
            for (int i = 0; i < days; i++) map[start.AddDays(i)] = 0m;

            const string sql = @"
                SELECT DATE(created_at) AS d, IFNULL(SUM(subtotal),0) AS total
                FROM orders
                WHERE status = 'PAID'
                  AND DATE(created_at) >= DATE(CURDATE() - INTERVAL @d DAY)
                GROUP BY DATE(created_at);";
            using (var cmd = new MySqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@d", days - 1);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var d = r.GetDateTime(0).Date;
                    var t = r.IsDBNull(1) ? 0 : r.GetDecimal(1);
                    if (map.ContainsKey(d)) map[d] = t;
                }
            }
            return map.Select(kv => new SalesPoint { Date = kv.Key, Total = kv.Value })
                      .OrderBy(p => p.Date)
                      .ToList();
        }

        // ปัดค่าสเกลให้สวย: 1/2/5 * 10^n
        private static decimal NiceMax(decimal x)
        {
            if (x <= 0) return 1;
            var exp = (int)Math.Floor(Math.Log10((double)x));
            var f = (double)(x / (decimal)Math.Pow(10, exp));
            double nf = (f <= 1) ? 1 : (f <= 2) ? 2 : (f <= 5) ? 5 : 10;
            return (decimal)(nf * Math.Pow(10, exp));
        }

        // ===== DTO =====
        private sealed class Kpis
        {
            public decimal RevenueAll { get; set; }
            public int OrdersAll { get; set; }
            public int Customers { get; set; }
            public int Products { get; set; }
        }

        private sealed class SalesPoint
        {
            public DateTime Date { get; set; }
            public decimal Total { get; set; }
        }

        private sealed class BarItem
        {
            public string Label { get; set; } = "";
            public decimal Value { get; set; }
            public int Height { get; set; }
            public bool ShowValue { get; set; }
        }

        private sealed class TickMark
        {
            public string Label { get; set; } = "";
            public double Y { get; set; }
            public double YLabel { get; set; }
            public decimal Value { get; set; }
        }
    }
}

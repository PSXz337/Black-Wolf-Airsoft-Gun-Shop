using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Falcon1.Adcont
{
    public partial class Report : UserControl
    {
        private readonly string connStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        public Report()
        {
            InitializeComponent();
            InitFilters();
            if (ReportTypeBox != null) ReportTypeBox.SelectedIndex = 0;
            _ = RefreshCurrentReportAsync();
        }

        // ---------- Filters ----------
        private void InitFilters()
        {
            DayBox.Items.Clear();
            DayBox.Items.Add(new ComboBoxItem { Content = "All", Tag = null });
            for (int d = 1; d <= 31; d++)
                DayBox.Items.Add(new ComboBoxItem { Content = d.ToString(), Tag = d });
            DayBox.SelectedIndex = 0;

            string[] thMonths = {
                "มกราคม","กุมภาพันธ์","มีนาคม","เมษายน","พฤษภาคม","มิถุนายน",
                "กรกฎาคม","สิงหาคม","กันยายน","ตุลาคม","พฤศจิกายน","ธันวาคม"
            };
            MonthBox.Items.Clear();
            MonthBox.Items.Add(new ComboBoxItem { Content = "All", Tag = null });
            for (int m = 1; m <= 12; m++)
                MonthBox.Items.Add(new ComboBoxItem { Content = thMonths[m - 1], Tag = m });
            MonthBox.SelectedIndex = 0;

            int nowY = DateTime.Now.Year;
            YearBox.Items.Clear();
            YearBox.Items.Add(new ComboBoxItem { Content = "All", Tag = null });
            for (int y = Math.Min(2023, nowY); y <= nowY; y++)
                YearBox.Items.Add(new ComboBoxItem { Content = y.ToString(), Tag = y });
            YearBox.SelectedIndex = 0;
        }

        private int? GetSelectedInt(ComboBox box)
        {
            if (box?.SelectedItem is ComboBoxItem it)
                return it.Tag == null ? (int?)null : (int.TryParse(it.Tag?.ToString(), out var v) ? v : null);
            return null;
        }

        private void BuildDateWhere(out string whereSql, out List<MySqlParameter> ps)
        {
            string dateCol = "o.created_at";
            ps = new();
            var where = new List<string>();

            var d = GetSelectedInt(DayBox);
            var m = GetSelectedInt(MonthBox);
            var y = GetSelectedInt(YearBox);

            if (y.HasValue) { where.Add($"YEAR({dateCol})=@y"); ps.Add(new MySqlParameter("@y", y.Value)); }
            if (m.HasValue) { where.Add($"MONTH({dateCol})=@m"); ps.Add(new MySqlParameter("@m", m.Value)); }
            if (d.HasValue) { where.Add($"DAY({dateCol})=@d"); ps.Add(new MySqlParameter("@d", d.Value)); }

            whereSql = where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "";
        }

        // ---------- Events ----------
        private async void BtnLoad_Click(object sender, RoutedEventArgs e) => await RefreshCurrentReportAsync();

        private async void ReportTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
            => await RefreshCurrentReportAsync();

        private void ShowPanel(bool transaction, bool topProducts, bool subcategory)
        {
            if (TransactionPanel != null) TransactionPanel.Visibility = transaction ? Visibility.Visible : Visibility.Collapsed;
            if (TopProductsPanel != null) TopProductsPanel.Visibility = topProducts ? Visibility.Visible : Visibility.Collapsed;
            if (SubcategoryPanel != null) SubcategoryPanel.Visibility = subcategory ? Visibility.Visible : Visibility.Collapsed;

            // KPI แสดงเฉพาะหมวดประวัติ
            if (KpiBar != null) KpiBar.Visibility = transaction ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task RefreshCurrentReportAsync()
        {
            int idx = ReportTypeBox?.SelectedIndex ?? 0;

            ShowPanel(transaction: idx == 0, topProducts: idx == 1, subcategory: idx == 2);

            switch (idx)
            {
                case 0:
                    await LoadTransactionsAsync();
                    await LoadTransactionSummaryAsync();   // KPI เฉพาะหมวดประวัติ
                    break;
                case 1:
                    await LoadTopProductsAsync();
                    ClearKpis();
                    break;
                case 2:
                    await LoadTopSubcategoriesAsync();
                    ClearKpis();
                    break;
                default:
                    await LoadTransactionsAsync();
                    await LoadTransactionSummaryAsync();
                    break;
            }
        }

        private void ClearKpis()
        {
            if (KpiOrders != null) KpiOrders.Text = "0";
            if (KpiLineItems != null) KpiLineItems.Text = "0";
            if (KpiQuantity != null) KpiQuantity.Text = "0";
            if (KpiRevenue != null) KpiRevenue.Text = "฿0.00";
        }

        // ---------- DB helpers ----------
        private Task<DataTable> ExecTableAsync(string sql, IEnumerable<MySqlParameter> ps)
        {
            return Task.Run(() =>
            {
                var dt = new DataTable();
                try
                {
                    using var conn = new MySqlConnection(connStr);
                    conn.Open();
                    using var cmd = new MySqlCommand(sql, conn);
                    foreach (var p in ps) cmd.Parameters.Add(p);
                    using var da = new MySqlDataAdapter(cmd);
                    da.Fill(dt);
                }
                catch (Exception ex)
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                        MessageBox.Show("โหลดข้อมูลล้มเหลว: " + ex.Message, "Error",
                            MessageBoxButton.OK, MessageBoxImage.Error));
                }
                return dt;
            });
        }

        private async Task TryFillGridAsync(string sql, IEnumerable<MySqlParameter> ps, DataGrid grid)
        {
            var dt = await ExecTableAsync(sql, ps);
            if (grid != null) grid.ItemsSource = dt.DefaultView;
        }

        // ---------- Queries ----------
        // 0) ประวัติการซื้อขาย (เพิ่ม Seq แทน OrderID บนหน้าจอ)
        private async Task LoadTransactionsAsync()
        {
            BuildDateWhere(out var whereSql, out var ps);

            string sql = $@"
SELECT
  o.id AS OrderID,
  o.username AS Customer,
  o.created_at AS Date,
  (SELECT COUNT(*) FROM order_items oi WHERE oi.order_id = o.id) AS Items,
  COALESCE(o.total_quantity,
           (SELECT COALESCE(SUM(oi2.quantity),0) FROM order_items oi2 WHERE oi2.order_id = o.id)) AS Qty,
  COALESCE(o.subtotal, 0) AS Total,
  o.status AS Status
FROM orders o
{whereSql}
ORDER BY o.created_at DESC";

            // ดึง DataTable มาใส่คอลัมน์ Seq (1..n) ก่อน bind
            var dt = await ExecTableAsync(sql, ps);

            if (!dt.Columns.Contains("Seq"))
                dt.Columns.Add("Seq", typeof(int));

            for (int i = 0; i < dt.Rows.Count; i++)
                dt.Rows[i]["Seq"] = i + 1;

            if (TransactionGrid != null)
                TransactionGrid.ItemsSource = dt.DefaultView;
        }

        // KPI สำหรับ “ประวัติการซื้อขาย”
        private async Task LoadTransactionSummaryAsync()
        {
            BuildDateWhere(out var whereSql, out var ps);

            string sql1 = $@"
SELECT
  COUNT(*)                                                   AS OrdersCount,
  SUM(COALESCE(o.total_quantity, (
      SELECT COALESCE(SUM(oi2.quantity),0) FROM order_items oi2 WHERE oi2.order_id = o.id
  )))                                                        AS TotalQty,
  SUM(COALESCE(o.subtotal,0))                                AS Revenue
FROM orders o
{whereSql};";

            string sql2 = $@"
SELECT COUNT(*) AS LineItems
FROM order_items oi
JOIN orders o ON o.id = oi.order_id
{whereSql};";

            var t1 = ExecTableAsync(sql1, ps);
            var t2 = ExecTableAsync(sql2, ps);
            await Task.WhenAll(t1, t2);

            try
            {
                if (t1.Result.Rows.Count > 0)
                {
                    var r = t1.Result.Rows[0];
                    long orders = r["OrdersCount"] == DBNull.Value ? 0 : Convert.ToInt64(r["OrdersCount"]);
                    long qty = r["TotalQty"] == DBNull.Value ? 0 : Convert.ToInt64(r["TotalQty"]);
                    decimal rev = r["Revenue"] == DBNull.Value ? 0m : Convert.ToDecimal(r["Revenue"]);

                    KpiOrders.Text = orders.ToString("N0");
                    KpiQuantity.Text = qty.ToString("N0");
                    KpiRevenue.Text = "฿" + rev.ToString("N2");
                }

                if (t2.Result.Rows.Count > 0)
                {
                    var r2 = t2.Result.Rows[0];
                    long lineItems = r2["LineItems"] == DBNull.Value ? 0 : Convert.ToInt64(r2["LineItems"]);
                    KpiLineItems.Text = lineItems.ToString("N0");
                }
            }
            catch { /* เงียบไว้ให้จอไปต่อได้ */ }
        }

        // 1) สินค้าขายดี
        private async Task LoadTopProductsAsync()
        {
            BuildDateWhere(out var whereSql, out var ps);

            string sql = $@"
SELECT
  oi.name                      AS Product,
  COALESCE(oi.subcategory,'—') AS Subcategory,
  COALESCE(oi.category,'—')    AS Category,
  SUM(oi.quantity)             AS Sold,
  SUM(oi.line_total)           AS Revenue
FROM orders o
JOIN order_items oi ON oi.order_id = o.id
{whereSql}
GROUP BY oi.product_id, oi.name, oi.subcategory, oi.category
ORDER BY Sold DESC, Revenue DESC
LIMIT 100";

            await TryFillGridAsync(sql, ps, TopProductGrid);
        }

        // 2) หมวดย่อยขายดี (กราฟแท่งแนวนอน)
        private async Task LoadTopSubcategoriesAsync()
        {
            BuildDateWhere(out var whereSql, out var ps);

            string sql = $@"
SELECT
  COALESCE(oi.subcategory,'—') AS Label,
  SUM(oi.quantity)             AS QtyValue,
  SUM(oi.line_total)           AS RevenueValue
FROM orders o
JOIN order_items oi ON oi.order_id = o.id
{whereSql}
GROUP BY COALESCE(oi.subcategory,'—')
ORDER BY QtyValue DESC
LIMIT 24;";
            var dt = await ExecTableAsync(sql, ps);

            // ให้ layout เสร็จก่อนค่อยคำนวณความสูงแท่ง
            await Dispatcher.Yield(DispatcherPriority.Loaded);

            double available = SubcategoryPanel.ActualHeight > 0 ? SubcategoryPanel.ActualHeight : 380;
            double maxHeight = Math.Max(160, available - 120);

            int maxQty = 0;
            foreach (DataRow r in dt.Rows)
            {
                int v = Convert.ToInt32(r["QtyValue"]);
                if (v > maxQty) maxQty = v;
            }

            var items = new List<BarItem>(dt.Rows.Count);
            foreach (DataRow r in dt.Rows)
            {
                int qty = Convert.ToInt32(r["QtyValue"]);
                decimal rev = r["RevenueValue"] == DBNull.Value ? 0m : Convert.ToDecimal(r["RevenueValue"]);
                double h = maxQty > 0 ? Math.Max(10, (qty / (double)maxQty) * maxHeight) : 10;

                items.Add(new BarItem
                {
                    Label = r["Label"]?.ToString() ?? "—",
                    Value = qty,
                    Revenue = rev,
                    Height = h
                });
            }

            SubcategoryChart.ItemsSource = items;
        }

        // ---------- View model ----------
        private class BarItem
        {
            public string Label { get; set; } = "—";
            public int Value { get; set; }
            public double Height { get; set; }
            public decimal Revenue { get; set; }
        }

        // ---------- เปิดหน้าต่างรายละเอียดคำสั่งซื้อ (อ้าง OrderID ที่ซ่อนไว้ในข้อมูล) ----------
        private void TransactionGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            OpenSelectedOrderDetail();
        }

        private void OpenSelectedOrderDetail_Click(object sender, RoutedEventArgs e)
        {
            OpenSelectedOrderDetail();
        }

        private void OpenSelectedOrderDetail()
        {
            if (TransactionGrid?.SelectedItem is DataRowView drv &&
                int.TryParse(drv["OrderID"]?.ToString(), out int orderId))
            {
                var dlg = new OrderItemsDialog(orderId, connStr)
                {
                    Owner = Window.GetWindow(this)
                };
                dlg.ShowDialog();
            }
        }
    }
}

using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;

namespace Falcon1.Services
{
    public static class OrderService
    {
        private static readonly CultureInfo _th = new("th-TH");

        private const string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        // ===== ค่าคงที่สถานะ (กันพิมพ์ผิด และใช้ร่วมกันทั้งไฟล์) =====
        public static class OrderStatus
        {
            public const string Placed = "PLACED";           // ลูกค้ากดสั่งซื้อสำเร็จ
            public const string AwaitReview = "AWAIT_REVIEW"; // แนบสลิปแล้ว รอแอดมินตรวจ
            public const string Paid = "PAID";               // อนุมัติสลิปแล้ว
            public const string Rejected = "REJECTED";       // แอดมินปฏิเสธ (คืนสต๊อก + เก็บสลิป)
        }

        // ===== สร้างคำสั่งซื้อ + ตัดสต๊อก =====
        public static async Task<int> SaveOrder(int userId, string username)
        {
            var cart = CartService.Instance;
            var items = cart.Items.ToList();
            if (items.Count == 0)
                throw new InvalidOperationException("ตะกร้าว่าง — ไม่สามารถบันทึกคำสั่งซื้อได้");

            int totalQty = items.Sum(i => i.Quantity);
            decimal subtotal = items.Sum(i => i.LineTotal);

            using var conn = new MySqlConnection(ConnStr);
            await conn.OpenAsync();
            using var tx = await conn.BeginTransactionAsync();

            try
            {
                int orderId;
                using (var cmd = new MySqlCommand(@"
INSERT INTO orders (user_id, username, status, total_quantity, subtotal, created_at, updated_at)
VALUES (@uid, @uname, @st, @qty, @subtotal, NOW(), NOW());
SELECT LAST_INSERT_ID();", conn, (MySqlTransaction)tx))
                {
                    cmd.Parameters.AddWithValue("@uid", userId);
                    cmd.Parameters.AddWithValue("@uname", username ?? "");
                    cmd.Parameters.AddWithValue("@st", OrderStatus.Placed);
                    cmd.Parameters.AddWithValue("@qty", totalQty);
                    cmd.Parameters.AddWithValue("@subtotal", subtotal);
                    object? scalar = await cmd.ExecuteScalarAsync();
                    orderId = Convert.ToInt32(scalar, _th);
                }

                using (var cmdItem = new MySqlCommand(@"
INSERT INTO order_items
(order_id, product_id, name, category, subcategory, price, quantity, line_total, image_path, created_at)
VALUES
(@oid, @pid, @name, @cat, @subcat, @price, @qty, @line, @img, NOW());", conn, (MySqlTransaction)tx))
                using (var cmdStock = new MySqlCommand(@"
UPDATE products
SET stock = GREATEST(0, stock - @qty), updated_at = NOW()
WHERE id = @pid;", conn, (MySqlTransaction)tx))
                {
                    cmdItem.Parameters.Add("@oid", MySqlDbType.Int32);
                    cmdItem.Parameters.Add("@pid", MySqlDbType.Int32);
                    cmdItem.Parameters.Add("@name", MySqlDbType.VarChar);
                    cmdItem.Parameters.Add("@cat", MySqlDbType.VarChar);
                    cmdItem.Parameters.Add("@subcat", MySqlDbType.VarChar);
                    cmdItem.Parameters.Add("@price", MySqlDbType.Decimal);
                    cmdItem.Parameters.Add("@qty", MySqlDbType.Int32);
                    cmdItem.Parameters.Add("@line", MySqlDbType.Decimal);
                    cmdItem.Parameters.Add("@img", MySqlDbType.VarChar);

                    cmdStock.Parameters.Add("@qty", MySqlDbType.Int32);
                    cmdStock.Parameters.Add("@pid", MySqlDbType.Int32);

                    foreach (var it in items)
                    {
                        int? pid = it.ProductId > 0 ? it.ProductId : (int?)null;

                        cmdItem.Parameters["@oid"].Value = orderId;
                        cmdItem.Parameters["@pid"].Value = pid.HasValue ? pid.Value : (object)DBNull.Value;
                        cmdItem.Parameters["@name"].Value = it.Name ?? "";
                        cmdItem.Parameters["@cat"].Value = it.Category ?? "";
                        cmdItem.Parameters["@subcat"].Value = it.SubCategory ?? "";
                        cmdItem.Parameters["@price"].Value = it.Price;
                        cmdItem.Parameters["@qty"].Value = it.Quantity;
                        cmdItem.Parameters["@line"].Value = it.LineTotal;
                        cmdItem.Parameters["@img"].Value = ToDbImagePath(it.MainImagePath);

                        await cmdItem.ExecuteNonQueryAsync();

                        if (pid.HasValue)
                        {
                            cmdStock.Parameters["@qty"].Value = it.Quantity;
                            cmdStock.Parameters["@pid"].Value = pid.Value;
                            await cmdStock.ExecuteNonQueryAsync();
                        }
                    }
                }

                await tx.CommitAsync();
                cart.Clear();
                return orderId;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        // ===== อัปโหลดสลิป + อัปเดตสถานะ =====
        public static async Task UpdateSlipPathAsync(int orderId, string sourceSlipPath, bool markPaid)
        {
            if (orderId <= 0)
                throw new ArgumentException("orderId invalid");
            if (string.IsNullOrWhiteSpace(sourceSlipPath) || !File.Exists(sourceSlipPath))
                throw new FileNotFoundException("ไม่พบไฟล์สลิป", sourceSlipPath);

            var rel = CopySlipToAppFolder(orderId, sourceSlipPath);

            using var conn = new MySqlConnection(ConnStr);
            await conn.OpenAsync();

            var sql = markPaid
                ? @"UPDATE orders
                    SET slip_path=@p, status=@paid, updated_at=NOW()
                    WHERE id=@id LIMIT 1;"
                : @"UPDATE orders
                    SET slip_path=@p, status=@await, updated_at=NOW()
                    WHERE id=@id AND status IN (@placed, @await) LIMIT 1;";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@p", rel);
            cmd.Parameters.AddWithValue("@id", orderId);
            cmd.Parameters.AddWithValue("@placed", OrderStatus.Placed);
            cmd.Parameters.AddWithValue("@await", OrderStatus.AwaitReview);
            cmd.Parameters.AddWithValue("@paid", OrderStatus.Paid);
            await cmd.ExecuteNonQueryAsync();
        }

        // ===== อัปเดตสถานะอิสระ =====
        public static async Task UpdateOrderStatusAsync(int orderId, string status)
        {
            if (orderId <= 0)
                throw new ArgumentException("orderId invalid");
            if (string.IsNullOrWhiteSpace(status))
                status = OrderStatus.Placed;

            using var conn = new MySqlConnection(ConnStr);
            await conn.OpenAsync();
            using var cmd = new MySqlCommand(@"
UPDATE orders SET status=@s, updated_at=NOW() WHERE id=@id LIMIT 1;", conn);
            cmd.Parameters.AddWithValue("@s", status);
            cmd.Parameters.AddWithValue("@id", orderId);
            await cmd.ExecuteNonQueryAsync();
        }

        // ====== ฝั่งแอดมิน ======
        public static async Task<DataTable> GetPendingPaymentsAsync()
        {
            using var conn = new MySqlConnection(ConnStr);
            await conn.OpenAsync();

            const string sql = @"
SELECT o.id AS order_id,
       o.user_id,
       o.username,
       o.subtotal,
       o.created_at,
       o.slip_path
FROM orders o
WHERE o.status = @await
ORDER BY o.created_at DESC;";

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@await", OrderStatus.AwaitReview);

            using var da = new MySqlDataAdapter(cmd);
            var dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        // อนุมัติ → PAID
        public static async Task<bool> ApprovePaymentAsync(int orderId)
        {
            if (orderId <= 0) return false;

            using var conn = new MySqlConnection(ConnStr);
            await conn.OpenAsync();
            using var cmd = new MySqlCommand(@"
UPDATE orders
SET status=@paid, updated_at=NOW()
WHERE id=@id AND status=@await LIMIT 1;", conn);
            cmd.Parameters.AddWithValue("@paid", OrderStatus.Paid);
            cmd.Parameters.AddWithValue("@await", OrderStatus.AwaitReview);
            cmd.Parameters.AddWithValue("@id", orderId);

            return (await cmd.ExecuteNonQueryAsync()) > 0;
        }

        // ปฏิเสธ → คืนสต๊อก + เก็บสลิป + สถานะ REJECTED
        public static async Task<bool> RejectPaymentAsync(int orderId)
        {
            if (orderId <= 0) return false;

            using var conn = new MySqlConnection(ConnStr);
            await conn.OpenAsync();
            using var tx = await conn.BeginTransactionAsync();

            try
            {
                string? st;
                using (var checkCmd = new MySqlCommand(
                    "SELECT status FROM orders WHERE id=@id FOR UPDATE;", conn, (MySqlTransaction)tx))
                {
                    checkCmd.Parameters.AddWithValue("@id", orderId);
                    st = await checkCmd.ExecuteScalarAsync() as string;
                }
                if (!string.Equals(st, OrderStatus.AwaitReview, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return false;
                }

                // คืนสต๊อก
                using (var restockCmd = new MySqlCommand(@"
UPDATE products p
JOIN order_items oi ON oi.product_id = p.id
SET p.stock = p.stock + oi.quantity,
    p.updated_at = NOW()
WHERE oi.order_id = @id;", conn, (MySqlTransaction)tx))
                {
                    restockCmd.Parameters.AddWithValue("@id", orderId);
                    await restockCmd.ExecuteNonQueryAsync();
                }

                // เปลี่ยนสถานะเป็น REJECTED (ไม่ล้างสลิป)
                using (var updCmd = new MySqlCommand(@"
UPDATE orders
SET status=@rej, updated_at=NOW()
WHERE id=@id AND status=@await LIMIT 1;", conn, (MySqlTransaction)tx))
                {
                    updCmd.Parameters.AddWithValue("@rej", OrderStatus.Rejected);
                    updCmd.Parameters.AddWithValue("@await", OrderStatus.AwaitReview);
                    updCmd.Parameters.AddWithValue("@id", orderId);

                    var rows = await updCmd.ExecuteNonQueryAsync();
                    if (rows == 0)
                    {
                        await tx.RollbackAsync();
                        return false;
                    }
                }

                await tx.CommitAsync();
                return true;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        // ===== Helpers =====
        private static string ToDbImagePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            try
            {
                var baseDir = AppDomain.CurrentDomain.BaseDirectory
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var full = Path.GetFullPath(path);
                if (full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                {
                    var rel = full.Substring(baseDir.Length).TrimStart('\\', '/');
                    return rel.Replace('\\', '/');
                }
                return path.Replace('\\', '/');
            }
            catch
            {
                return path ?? "";
            }
        }

        private static string CopySlipToAppFolder(int orderId, string src)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var slipDir = Path.Combine(baseDir, "images", "slips");
            Directory.CreateDirectory(slipDir);

            var ext = Path.GetExtension(src);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".png";

            var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", _th);
            var fileName = $"{orderId}_{ts}{ext}";
            var dest = Path.Combine(slipDir, fileName);

            File.Copy(src, dest, overwrite: true);

            var rel = Path.GetRelativePath(baseDir, dest).Replace('\\', '/');
            return rel;
        }
    }
}

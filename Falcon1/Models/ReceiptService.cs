using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using MySql.Data.MySqlClient;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Falcon1.Services
{
    public static partial class ReceiptService
    {
        private static readonly CultureInfo _th = new("th-TH");

        private const string ConnStr =
            "server=localhost;user=root;password=;database=gunshopdb;Charset=utf8mb4;";

        // ฟอนต์ไทย (ถ้าไม่ได้เรียก InitFonts จะใช้ฟอนต์ระบบ)
        private static string _fontFamily = "Sarabun";

        /// <summary>เรียกครั้งเดียวตอนเริ่มแอป เพื่อลงฟอนต์ไทยจากไฟล์ .ttf</summary>
        public static void InitFonts()
        {
            try
            {
                QuestPDF.Settings.License = LicenseType.Community;

                string fontsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts");
                string regular = Path.Combine(fontsDir, "Sarabun-Regular.ttf");
                string bold = Path.Combine(fontsDir, "Sarabun-Bold.ttf");

                if (File.Exists(regular)) FontManager.RegisterFont(File.OpenRead(regular));
                if (File.Exists(bold)) FontManager.RegisterFont(File.OpenRead(bold));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("InitFonts error: " + ex.Message);
            }
        }

        /// <summary>
        /// สร้างใบเสร็จจาก DB
        /// - ถ้า subtotalIsInclusive = true (ค่าเริ่มต้น): ถือว่า orders.subtotal "รวม VAT แล้ว" -> ถอยภาษีออก
        /// - ถ้า subtotalIsInclusive = false: ถือว่า orders.subtotal "ก่อน VAT" -> บวก VAT เพิ่ม
        /// </summary>
        public static string GenerateReceiptFromDb(
            int orderId,
            string storeName = "Black Wolf Airsoft Gun Shop",
            string storeAddress = "123 หมู่ 4 ต.ในเมือง อ.เมือง จ.ขอนแก่น 40000",
            bool subtotalIsInclusive = true,
            decimal vatRate = 0.07m
        )
        {
            QuestPDF.Settings.License = LicenseType.Community;

            // ----- 1) ดึงข้อมูลจาก DB -----
            OrderHeader? order = null;
            var items = new List<OrderLine>();

            using (var conn = new MySqlConnection(ConnStr))
            {
                conn.Open();

                // Header: ดึง first_name, last_name จาก users มา join ด้วย
                using (var cmd = new MySqlCommand(@"
SELECT  o.id,
        o.user_id,
        o.username,
        o.status,
        o.total_quantity,
        o.subtotal,
        o.created_at,
        u.first_name,
        u.last_name
FROM orders o
LEFT JOIN users u ON o.user_id = u.id
WHERE o.id = @id
LIMIT 1;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    using var rdr = cmd.ExecuteReader();
                    if (rdr.Read())
                    {
                        // sanitize ค่า first/last กันกรณี null, 'NULL', 'null', white-space
                        string first = SafeText(rdr, "first_name");
                        string last = SafeText(rdr, "last_name");
                        string fullName = BuildFullName(first, last);

                        order = new OrderHeader
                        {
                            Id = rdr.GetInt32("id"),
                            UserId = rdr.GetInt32("user_id"),
                            // หาก fullName ว่าง -> ใช้ username จาก orders
                            Username = string.IsNullOrWhiteSpace(fullName) ? rdr.GetString("username") : fullName,
                            Status = rdr.GetString("status"),
                            TotalQuantity = rdr.GetInt32("total_quantity"),
                            Subtotal = rdr.GetDecimal("subtotal"),
                            CreatedAt = rdr.GetDateTime("created_at")
                        };
                    }
                }

                if (order == null)
                    throw new InvalidOperationException("ไม่พบคำสั่งซื้อ #" + orderId);

                // Items
                using (var cmd = new MySqlCommand(@"
SELECT product_id, name, category, subcategory, price, quantity, line_total, image_path
FROM order_items
WHERE order_id = @id
ORDER BY id;", conn))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    using var rdr = cmd.ExecuteReader();
                    while (rdr.Read())
                    {
                        items.Add(new OrderLine
                        {
                            ProductId = rdr.GetInt32("product_id"),
                            Name = rdr.IsDBNull("name") ? "" : rdr.GetString("name"),
                            Category = rdr.IsDBNull("category") ? "" : rdr.GetString("category"),
                            SubCategory = rdr.IsDBNull("subcategory") ? "" : rdr.GetString("subcategory"),
                            Price = rdr.GetDecimal("price"),
                            Quantity = rdr.GetInt32("quantity"),
                            LineTotal = rdr.GetDecimal("line_total"),
                            ImagePath = rdr.IsDBNull("image_path") ? null : rdr.GetString("image_path")
                        });
                    }
                }
            }

            if (items.Count == 0)
                throw new InvalidOperationException("คำสั่งซื้อ #" + orderId + " ไม่มีรายการสินค้า");

            // ----- 2) เตรียมไฟล์ปลายทาง -----
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Receipts");
            Directory.CreateDirectory(dir);
            string filePath = Path.Combine(dir, $"Receipt_{orderId}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");

            // ----- 2.5) คำนวณยอดตามโหมด -----
            decimal vat, net, total;
            if (subtotalIsInclusive)
            {
                // ถอย VAT จากยอดรวมที่รวมภาษีแล้ว
                total = order!.Subtotal;
                net = Math.Round(total / (1m + vatRate), 2, MidpointRounding.AwayFromZero);
                vat = Math.Round(total - net, 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                // บวก VAT จากยอดก่อนภาษี
                net = order!.Subtotal;
                vat = Math.Round(net * vatRate, 2, MidpointRounding.AwayFromZero);
                total = net + vat;
            }

            // ----- 3) เรนเดอร์ PDF -----
            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(25);
                    page.MarginLeft(50);
                    page.MarginRight(50);
                    page.DefaultTextStyle(TextStyle.Default.FontFamily(_fontFamily).FontSize(11));

                    // ===== Header =====
                    page.Header().Column(col =>
                    {
                        col.Spacing(8);
                        col.Item().AlignCenter().Text(t => t.Span(storeName).FontSize(16).SemiBold());
                        col.Item().Text(t => t.Span("ใบเสร็จรับเงิน / ใบสั่งซื้อ").FontSize(14).SemiBold().FontColor(Colors.Grey.Darken1));
                        col.Item().Text(" ");
                    });

                    // ===== Content =====
                    page.Content().Column(col =>
                    {
                        col.Spacing(10);

                        // --- แถวข้อมูลออเดอร์: 2 คอลัมน์ ---
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"หมายเลขออเดอร์ : ORD-000{order!.Id}");
                            r.RelativeItem().AlignRight().Text($"วันที่ : {order.CreatedAt:dd/MM/yyyy HH:mm:ss}");
                        });

                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"ผู้ทำรายการ : {order!.Username} (ID: {order.UserId})");
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("สถานะ : ").SemiBold();
                                t.Span(order!.Status);
                            });
                        });

                        col.Item().Text(" ");

                        // ===== ตารางสินค้า =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(4);   // รายการสินค้า
                                cols.ConstantColumn(70);  // จำนวน
                                cols.ConstantColumn(100); // ราคาต่อหน่วย
                                cols.ConstantColumn(100); // ราคารวม
                            });

                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("รายการสินค้า");
                                h.Cell().Element(HeaderCell).AlignRight().Text("จำนวน");
                                h.Cell().Element(HeaderCell).AlignRight().Text("ราคาต่อหน่วย");
                                h.Cell().Element(HeaderCell).AlignRight().Text("ราคารวม");

                                static IContainer HeaderCell(IContainer cc) =>
                                    cc.DefaultTextStyle(x => x.SemiBold())
                                      .Background(Colors.Grey.Lighten2)
                                      .Border(1).BorderColor(Colors.Grey.Lighten1)
                                      .PaddingVertical(6).PaddingHorizontal(8);
                            });

                            int idx = 1;
                            bool alt = false;
                            foreach (var it in items)
                            {
                                table.Cell().Element(c => BodyCell(c, alt)).Text($"{idx}. {it.Name}");
                                table.Cell().Element(c => BodyCell(c, alt).AlignRight())
                                            .Text(it.Quantity.ToString("N0", _th));
                                table.Cell().Element(c => BodyCell(c, alt).AlignRight())
                                            .Text(FormatMoney(it.Price));
                                table.Cell().Element(c => BodyCell(c, alt).AlignRight())
                                            .Text(FormatMoney(it.LineTotal));

                                idx++;
                                alt = !alt;
                            }

                            static IContainer BodyCell(IContainer cc, bool alternate)
                            {
                                var bg = alternate ? Colors.Grey.Lighten5 : Colors.White;
                                return cc.Background(bg)
                                         .Border(1).BorderColor(Colors.Grey.Lighten2)
                                         .PaddingVertical(6).PaddingHorizontal(8);
                            }
                        });

                        col.Item().Text(" ");

                        // ===== สรุปยอด (จัดรูปแบบที่สั่ง) =====
                        // แถว 1: ยอดรวมก่อนภาษี (ซ้าย)
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"ยอดรวมก่อนภาษี: {FormatMoney(net)}");
                            r.RelativeItem(); // เว้นขวาว่าง
                        });

                        // แถว 2: รวมภาษี (ซ้าย) — ยอดรวมสุทธิ (ขวา เน้น)
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"รวมภาษี (VAT {(vatRate * 100m):0.#}%): {FormatMoney(vat)}");
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span($"ยอดรวมสุทธิ: {FormatMoney(total)}").FontSize(14).SemiBold();
                            });
                        });

                        col.Item().Text(" ");
                        col.Item().Text(t => t.Span("วิธีการชำระเงิน : QR Code (PromptPay)").FontSize(10));
                    });

                    // ===== Footer =====
                    page.Footer().Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Spacing(2);
                            c.Item().Text(t => t.Span("โทร: 099-024-8137").FontSize(10).SemiBold());
                            if (!string.IsNullOrWhiteSpace(storeAddress))
                                c.Item().Text(t => t.Span("ที่อยู่: " + storeAddress).FontSize(9));
                            c.Item().Text(t => t.Span("ขอบคุณที่ใช้บริการ").FontSize(9));
                        });

                        r.ConstantItem(150)
                         .AlignRight()
                         .DefaultTextStyle(TextStyle.Default.FontSize(9))
                         .Text(x =>
                         {
                             x.Span("หน้า ");
                             x.CurrentPageNumber();
                             x.Span(" / ");
                             x.TotalPages();
                         });
                    });
                });
            }).GeneratePdf(filePath);

            return filePath;
        }

        private static string FormatMoney(decimal value) =>
            value.ToString("฿#,##0.00", _th);

        // ===== Helpers: ทำความสะอาดข้อมูลชื่อ-นามสกุล =====
        private static string SafeText(MySqlDataReader rdr, string col)
        {
            if (rdr.IsDBNull(col)) return "";
            var raw = (rdr[col]?.ToString() ?? "").Trim();
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var lower = raw.ToLowerInvariant();
            // กันเคสที่ฐานชอบเก็บเป็น 'null', 'NULL', 'N/A', '-' ฯลฯ
            if (lower == "null" || lower == "n/a" || lower == "na" || raw == "-") return "";
            return raw;
        }

        private static string BuildFullName(string first, string last)
        {
            // ใช้ทั้งคู่ถ้ามี, ถ้ามีข้างเดียวก็ใช้เฉพาะข้างนั้น, ถ้าไม่มีเลยให้ว่าง
            if (!string.IsNullOrWhiteSpace(first) && !string.IsNullOrWhiteSpace(last))
                return (first + " " + last).Trim();
            if (!string.IsNullOrWhiteSpace(first))
                return first.Trim();
            if (!string.IsNullOrWhiteSpace(last))
                return last.Trim();
            return "";
        }

        // ===== โครงข้อมูลภายใน =====
        private sealed class OrderHeader
        {
            public int Id { get; set; }
            public int UserId { get; set; }
            public string Username { get; set; } = "";
            public string Status { get; set; } = "PLACED";
            public int TotalQuantity { get; set; }
            public decimal Subtotal { get; set; } // โหมดเริ่มต้น: รวม VAT แล้ว
            public DateTime CreatedAt { get; set; }
        }

        private sealed class OrderLine
        {
            public int ProductId { get; set; }
            public string? Name { get; set; }
            public string? Category { get; set; }
            public string? SubCategory { get; set; }
            public decimal Price { get; set; }
            public int Quantity { get; set; }
            public decimal LineTotal { get; set; }
            public string? ImagePath { get; set; }
        }

        public static void Open(string pdfPath)
        {
            if (File.Exists(pdfPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = pdfPath,
                    UseShellExecute = true
                });
            }
        }
    }
}

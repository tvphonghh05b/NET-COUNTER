using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using InternetMonitor.Models;

namespace InternetMonitor.Services;

public enum CsvExportTarget
{
    Apps,
    Daily,
    Monthly
}

public static class ExportService
{
    private const double BytesPerMb = 1024.0 * 1024.0;
    private static readonly Encoding Utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    public static void ExportToExcel(string filePath, StorageService storage, bool appMonthScope)
    {
        using var wb = new XLWorkbook();

        BuildMonthlySheet(wb, storage.GetMonthlyHistory());
        BuildDailySheet(wb, storage.GetDailyHistory());
        BuildAppsSheet(wb, storage.GetAppBreakdown(appMonthScope), appMonthScope);

        wb.SaveAs(filePath);
    }

    public static void ExportToCsv(string filePath, StorageService storage, CsvExportTarget target, bool appMonthScope)
    {
        var sb = new StringBuilder();

        switch (target)
        {
            case CsvExportTarget.Monthly:
                sb.AppendLine("Thang,So ngay,Tai xuong Net (MB),Tai len Net (MB),IPv4 (MB),IPv6 (MB),Tong Internet (MB),Tong Internet,Luu luong LAN (MB),Luu luong LAN");
                foreach (var m in storage.GetMonthlyHistory())
                {
                    sb.AppendLine(string.Join(",",
                        Csv(m.Month),
                        m.TrackedDays.ToString(CultureInfo.InvariantCulture),
                        MbStr(m.Total.DownloadBytes),
                        MbStr(m.Total.UploadBytes),
                        MbStr(m.Total.IPv4Bytes),
                        MbStr(m.Total.IPv6Bytes),
                        MbStr(m.Total.TotalBytes),
                        Csv(FormatBytes(m.Total.TotalBytes)),
                        MbStr(m.Total.LanTotalBytes),
                        Csv(FormatBytes(m.Total.LanTotalBytes))));
                }
                break;

            case CsvExportTarget.Daily:
                sb.AppendLine("Ngay,Tai xuong Net (MB),Tai len Net (MB),IPv4 (MB),IPv6 (MB),Tong Internet (MB),Tong Internet,Luu luong LAN (MB),Luu luong LAN");
                foreach (var d in storage.GetDailyHistory())
                {
                    sb.AppendLine(string.Join(",",
                        Csv(d.Date),
                        MbStr(d.Total.DownloadBytes),
                        MbStr(d.Total.UploadBytes),
                        MbStr(d.Total.IPv4Bytes),
                        MbStr(d.Total.IPv6Bytes),
                        MbStr(d.Total.TotalBytes),
                        Csv(FormatBytes(d.Total.TotalBytes)),
                        MbStr(d.Total.LanTotalBytes),
                        Csv(FormatBytes(d.Total.LanTotalBytes))));
                }
                break;

            case CsvExportTarget.Apps:
                string scopeLabel = appMonthScope ? "Thang hien tai" : "Hom nay";
                sb.AppendLine("Pham vi,Ung dung / Tien trinh,Tai xuong Net (MB),Tai len Net (MB),IPv4 (MB),IPv6 (MB),Tong Internet (MB),Tong Internet,Luu luong LAN (MB),Luu luong LAN");
                foreach (var (proc, st) in storage.GetAppBreakdown(appMonthScope))
                {
                    sb.AppendLine(string.Join(",",
                        Csv(scopeLabel),
                        Csv(proc),
                        MbStr(st.DownloadBytes),
                        MbStr(st.UploadBytes),
                        MbStr(st.IPv4Bytes),
                        MbStr(st.IPv6Bytes),
                        MbStr(st.TotalBytes),
                        Csv(FormatBytes(st.TotalBytes)),
                        MbStr(st.LanTotalBytes),
                        Csv(FormatBytes(st.LanTotalBytes))));
                }
                break;
        }

        File.WriteAllText(filePath, sb.ToString(), Utf8Bom);
    }

    private static void BuildMonthlySheet(XLWorkbook wb, List<MonthlySummary> monthly)
    {
        var ws = wb.Worksheets.Add("Lich_su_thang");
        string[] headers =
        {
            "Tháng", "Số ngày", "Tải xuống Net (MB)", "Tải lên Net (MB)",
            "IPv4 (MB)", "IPv6 (MB)", "Tổng Internet (MB)", "Tổng Internet",
            "Lưu lượng LAN (MB)", "Lưu lượng LAN"
        };
        WriteHeaderRow(ws, headers);

        int row = 2;
        long sumNet = 0, sumLan = 0;
        foreach (var m in monthly)
        {
            ws.Cell(row, 1).Value = m.Month;
            ws.Cell(row, 2).Value = m.TrackedDays;
            ws.Cell(row, 3).Value = ToMb(m.Total.DownloadBytes);
            ws.Cell(row, 4).Value = ToMb(m.Total.UploadBytes);
            ws.Cell(row, 5).Value = ToMb(m.Total.IPv4Bytes);
            ws.Cell(row, 6).Value = ToMb(m.Total.IPv6Bytes);
            ws.Cell(row, 7).Value = ToMb(m.Total.TotalBytes);
            ws.Cell(row, 8).Value = FormatBytes(m.Total.TotalBytes);
            ws.Cell(row, 9).Value = ToMb(m.Total.LanTotalBytes);
            ws.Cell(row, 10).Value = FormatBytes(m.Total.LanTotalBytes);

            sumNet += m.Total.TotalBytes;
            sumLan += m.Total.LanTotalBytes;
            row++;
        }

        if (monthly.Count > 0)
        {
            int lastData = row - 1;
            ws.Cell(row, 1).Value = "TỔNG CỘNG";
            ws.Cell(row, 2).FormulaA1 = $"SUM(B2:B{lastData})";
            ws.Cell(row, 3).FormulaA1 = $"SUM(C2:C{lastData})";
            ws.Cell(row, 4).FormulaA1 = $"SUM(D2:D{lastData})";
            ws.Cell(row, 5).FormulaA1 = $"SUM(E2:E{lastData})";
            ws.Cell(row, 6).FormulaA1 = $"SUM(F2:F{lastData})";
            ws.Cell(row, 7).FormulaA1 = $"SUM(G2:G{lastData})";
            ws.Cell(row, 8).Value = FormatBytes(sumNet);
            ws.Cell(row, 9).FormulaA1 = $"SUM(I2:I{lastData})";
            ws.Cell(row, 10).Value = FormatBytes(sumLan);
            StyleTotalRow(ws, row, headers.Length);
        }

        FormatNumericColumns(ws, 2, Math.Max(2, row), new[] { 3, 4, 5, 6, 7, 9 });
        FinalizeSheet(ws, headers.Length);
    }

    private static void BuildDailySheet(XLWorkbook wb, List<DailyRecord> daily)
    {
        var ws = wb.Worksheets.Add("Lich_su_ngay");
        string[] headers =
        {
            "Ngày", "Tải xuống Net (MB)", "Tải lên Net (MB)",
            "IPv4 (MB)", "IPv6 (MB)", "Tổng Internet (MB)", "Tổng Internet",
            "Lưu lượng LAN (MB)", "Lưu lượng LAN"
        };
        WriteHeaderRow(ws, headers);

        int row = 2;
        long sumNet = 0, sumLan = 0;
        foreach (var d in daily)
        {
            ws.Cell(row, 1).Value = d.Date;
            ws.Cell(row, 2).Value = ToMb(d.Total.DownloadBytes);
            ws.Cell(row, 3).Value = ToMb(d.Total.UploadBytes);
            ws.Cell(row, 4).Value = ToMb(d.Total.IPv4Bytes);
            ws.Cell(row, 5).Value = ToMb(d.Total.IPv6Bytes);
            ws.Cell(row, 6).Value = ToMb(d.Total.TotalBytes);
            ws.Cell(row, 7).Value = FormatBytes(d.Total.TotalBytes);
            ws.Cell(row, 8).Value = ToMb(d.Total.LanTotalBytes);
            ws.Cell(row, 9).Value = FormatBytes(d.Total.LanTotalBytes);

            sumNet += d.Total.TotalBytes;
            sumLan += d.Total.LanTotalBytes;
            row++;
        }

        if (daily.Count > 0)
        {
            int lastData = row - 1;
            ws.Cell(row, 1).Value = "TỔNG CỘNG";
            ws.Cell(row, 2).FormulaA1 = $"SUM(B2:B{lastData})";
            ws.Cell(row, 3).FormulaA1 = $"SUM(C2:C{lastData})";
            ws.Cell(row, 4).FormulaA1 = $"SUM(D2:D{lastData})";
            ws.Cell(row, 5).FormulaA1 = $"SUM(E2:E{lastData})";
            ws.Cell(row, 6).FormulaA1 = $"SUM(F2:F{lastData})";
            ws.Cell(row, 7).Value = FormatBytes(sumNet);
            ws.Cell(row, 8).FormulaA1 = $"SUM(H2:H{lastData})";
            ws.Cell(row, 9).Value = FormatBytes(sumLan);
            StyleTotalRow(ws, row, headers.Length);
        }

        FormatNumericColumns(ws, 2, Math.Max(2, row), new[] { 2, 3, 4, 5, 6, 8 });
        FinalizeSheet(ws, headers.Length);
    }

    private static void BuildAppsSheet(XLWorkbook wb, List<(string ProcessName, TrafficStats Stats)> apps, bool appMonthScope)
    {
        string sheetName = appMonthScope ? "Ung_dung_Thang" : "Ung_dung_Hom_nay";
        var ws = wb.Worksheets.Add(sheetName);
        string[] headers =
        {
            "Ứng dụng / Tiến trình", "Tải xuống Net (MB)", "Tải lên Net (MB)",
            "IPv4 (MB)", "IPv6 (MB)", "Tổng Internet (MB)", "Tổng Internet",
            "Lưu lượng LAN (MB)", "Lưu lượng LAN"
        };
        WriteHeaderRow(ws, headers);

        int row = 2;
        long sumNet = 0, sumLan = 0;
        foreach (var (proc, st) in apps)
        {
            ws.Cell(row, 1).Value = proc;
            ws.Cell(row, 2).Value = ToMb(st.DownloadBytes);
            ws.Cell(row, 3).Value = ToMb(st.UploadBytes);
            ws.Cell(row, 4).Value = ToMb(st.IPv4Bytes);
            ws.Cell(row, 5).Value = ToMb(st.IPv6Bytes);
            ws.Cell(row, 6).Value = ToMb(st.TotalBytes);
            ws.Cell(row, 7).Value = FormatBytes(st.TotalBytes);
            ws.Cell(row, 8).Value = ToMb(st.LanTotalBytes);
            ws.Cell(row, 9).Value = FormatBytes(st.LanTotalBytes);

            sumNet += st.TotalBytes;
            sumLan += st.LanTotalBytes;
            row++;
        }

        if (apps.Count > 0)
        {
            int lastData = row - 1;
            ws.Cell(row, 1).Value = "TỔNG CỘNG";
            ws.Cell(row, 2).FormulaA1 = $"SUM(B2:B{lastData})";
            ws.Cell(row, 3).FormulaA1 = $"SUM(C2:C{lastData})";
            ws.Cell(row, 4).FormulaA1 = $"SUM(D2:D{lastData})";
            ws.Cell(row, 5).FormulaA1 = $"SUM(E2:E{lastData})";
            ws.Cell(row, 6).FormulaA1 = $"SUM(F2:F{lastData})";
            ws.Cell(row, 7).Value = FormatBytes(sumNet);
            ws.Cell(row, 8).FormulaA1 = $"SUM(H2:H{lastData})";
            ws.Cell(row, 9).Value = FormatBytes(sumLan);
            StyleTotalRow(ws, row, headers.Length);
        }

        FormatNumericColumns(ws, 2, Math.Max(2, row), new[] { 2, 3, 4, 5, 6, 8 });
        FinalizeSheet(ws, headers.Length);
    }

    private static void WriteHeaderRow(IXLWorksheet ws, string[] headers)
    {
        for (int i = 0; i < headers.Length; i++)
            ws.Cell(1, i + 1).Value = headers[i];

        var headerRange = ws.Range(1, 1, 1, headers.Length);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9E8F6");
        headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        headerRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
    }

    private static void StyleTotalRow(IXLWorksheet ws, int row, int colCount)
    {
        var range = ws.Range(row, 1, row, colCount);
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#F2F4F7");
        range.Style.Border.TopBorder = XLBorderStyleValues.Thin;
    }

    private static void FormatNumericColumns(IXLWorksheet ws, int startRow, int endRow, int[] columns)
    {
        foreach (int col in columns)
            ws.Range(startRow, col, endRow, col).Style.NumberFormat.Format = "#,##0.00";
    }

    private static void FinalizeSheet(IXLWorksheet ws, int colCount)
    {
        ws.SheetView.FreezeRows(1);
        for (int i = 1; i <= colCount; i++)
            ws.Column(i).Width = i == 1 ? 24 : 18;

        try
        {
            ws.Columns(1, colCount).AdjustToContents(12, 42);
        }
        catch
        {
            // Giữ độ rộng mặc định nếu hệ thống thiếu font đo tự động
        }
    }

    private static double ToMb(long bytes) => Math.Round(bytes / BytesPerMb, 3);

    private static string MbStr(long bytes) =>
        (bytes / BytesPerMb).ToString("0.000", CultureInfo.InvariantCulture);

    private static string Csv(string value)
    {
        if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return idx == 0 ? $"{val:0} {units[idx]}" : $"{val:0.00} {units[idx]}";
    }
}

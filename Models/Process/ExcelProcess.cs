using System.Data;
using OfficeOpenXml;

namespace DemoMVC.Models.Process
{
    public class ExcelProcess
    {
        private static bool _licenseConfigured;
        private static readonly object LicenseLock = new();

        public ExcelProcess()
        {
            EnsureLicenseConfigured();
        }

        public static void EnsureLicenseConfigured()
        {
            if (_licenseConfigured)
            {
                return;
            }

            lock (LicenseLock)
            {
                if (!_licenseConfigured)
                {
                    ExcelPackage.License.SetNonCommercialPersonal("DemoMVC");
                    _licenseConfigured = true;
                }
            }
        }

        public DataTable ExcelToDataTable(string strPath)
        {
            EnsureLicenseConfigured();

            FileInfo fi = new FileInfo(strPath);
            DataTable dt = new DataTable();

            using (ExcelPackage excelPackage = new ExcelPackage(fi))
            {
                ExcelWorksheet? worksheet = excelPackage.Workbook.Worksheets.FirstOrDefault();
                if (worksheet?.Dimension == null)
                {
                    return dt;
                }

                int startRow = worksheet.Dimension.Start.Row;
                int endRow = worksheet.Dimension.End.Row;
                int startCol = worksheet.Dimension.Start.Column;
                int endCol = worksheet.Dimension.End.Column;

                // Dòng 1: Đọc tiêu đề làm tên cột cho DataTable
                for (int col = startCol; col <= endCol; col++)
                {
                    string columnName = worksheet.Cells[startRow, col].Text?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(columnName))
                    {
                        columnName = $"Column_{col}";
                    }

                    if (dt.Columns.Contains(columnName))
                    {
                        columnName = $"{columnName}_{col}";
                    }

                    dt.Columns.Add(columnName);
                }

                // Từ dòng 2 trở đi: Đọc dữ liệu từng dòng đưa vào DataTable
                for (int row = startRow + 1; row <= endRow; row++)
                {
                    DataRow newRow = dt.NewRow();
                    bool hasValue = false;

                    for (int col = startCol; col <= endCol; col++)
                    {
                        string cellValue = worksheet.Cells[row, col].Text?.Trim() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(cellValue))
                        {
                            hasValue = true;
                        }

                        newRow[col - startCol] = cellValue;
                    }

                    if (hasValue)
                    {
                        dt.Rows.Add(newRow);
                    }
                }
            }

            return dt;
        }
    }
}

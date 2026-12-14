using DemoMVC.Controllers;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Models.Process;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using Xunit;

namespace DemoMVC.Tests;

public sealed class ExcelProcessTests
{
    [Fact]
    public void ExcelToDataTable_ReadsHeaderAndDataRowsUsingEPPlus()
    {
        ExcelProcess.EnsureLicenseConfigured();
        var tempFile = Path.Combine(Path.GetTempPath(), $"excel_process_test_{Guid.NewGuid():N}.xlsx");

        try
        {
            using (var package = new ExcelPackage())
            {
                var sheet = package.Workbook.Worksheets.Add("Sheet 1");
                sheet.Cells["A1"].Value = "StudentCode";
                sheet.Cells["B1"].Value = "FullName";
                sheet.Cells["C1"].Value = "Email";

                sheet.Cells["A2"].Value = "2621050001";
                sheet.Cells["B2"].Value = "Nguyen Van A";
                sheet.Cells["C2"].Value = "a@student.local";

                // Dòng trống giữa/cuối phải được bỏ qua
                sheet.Cells["A4"].Value = "2621050002";
                sheet.Cells["B4"].Value = "Tran Thi B";
                sheet.Cells["C4"].Value = "b@student.local";

                package.SaveAs(new FileInfo(tempFile));
            }

            var excelProcess = new ExcelProcess();
            var dt = excelProcess.ExcelToDataTable(tempFile);

            Assert.Equal(3, dt.Columns.Count);
            Assert.Equal("StudentCode", dt.Columns[0].ColumnName);
            Assert.Equal("FullName", dt.Columns[1].ColumnName);
            Assert.Equal("Email", dt.Columns[2].ColumnName);

            Assert.Equal(2, dt.Rows.Count);
            Assert.Equal("2621050001", dt.Rows[0]["StudentCode"]);
            Assert.Equal("Tran Thi B", dt.Rows[1]["FullName"]);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task StudentController_DownloadAndUpload_RoundTripsExcelData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new ApplicationDbContext(options);
        await context.Database.EnsureCreatedAsync();

        context.Student.Add(new Student
        {
            StudentCode = "2621050001",
            FullName = "Nguyen Van An",
            Email = "an@student.local",
            Address = "Ha Noi",
            AdmissionYear = 2026,
            TrainingSystemCode = "21",
            MajorCode = "05",
            DepartmentCode = "CNTT"
        });
        await context.SaveChangesAsync();

        var controller = new StudentController(context)
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), new InMemoryTempDataProvider())
        };

        // 1. Kiểm tra Export (Download)
        var downloadResult = Assert.IsType<FileStreamResult>(controller.Download());
        Assert.Equal("StudentList.xlsx", downloadResult.FileDownloadName);

        using var exportedStream = new MemoryStream();
        await downloadResult.FileStream.CopyToAsync(exportedStream);
        exportedStream.Position = 0;

        // Thêm 1 sinh viên mới vào file Excel vừa export (thử cả số 5 cho MajorCode để test tự chuẩn hóa "05")
        using var uploadStream = new MemoryStream();
        using (var package = new ExcelPackage(exportedStream))
        {
            var sheet = package.Workbook.Worksheets["Sheet 1"]!;
            Assert.Equal("StudentCode", sheet.Cells["A1"].Text);
            Assert.Equal("2621050001", sheet.Cells["A2"].Text);

            sheet.Cells["A3"].Value = "2621050002";
            sheet.Cells["B3"].Value = "Le Thi Binh";
            sheet.Cells["C3"].Value = "binh@student.local";
            sheet.Cells["D3"].Value = "Hai Phong";
            sheet.Cells["E3"].Value = 2026;
            sheet.Cells["F3"].Value = 21;
            sheet.Cells["G3"].Value = 5;
            sheet.Cells["H3"].Value = "KT";

            package.SaveAs(uploadStream);
        }

        uploadStream.Position = 0;
        IFormFile formFile = new FormFile(uploadStream, 0, uploadStream.Length, "file", "TestImport.xlsx");

        // 2. Kiểm tra Import (Upload)
        var uploadResult = await controller.Upload(formFile);
        var redirect = Assert.IsType<RedirectToActionResult>(uploadResult);
        Assert.Equal(nameof(StudentController.Index), redirect.ActionName);

        var allStudents = await context.Student.OrderBy(s => s.StudentCode).ToListAsync();
        Assert.Equal(2, allStudents.Count);
        Assert.Equal("2621050002", allStudents[1].StudentCode);
        Assert.Equal("Le Thi Binh", allStudents[1].FullName);
        Assert.Equal("05", allStudents[1].MajorCode);
        Assert.Equal("KT", allStudents[1].DepartmentCode);
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        private readonly Dictionary<string, object> _data = new();
        public IDictionary<string, object> LoadTempData(HttpContext context) => _data;
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}

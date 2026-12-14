using System.Data;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Models.Process;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;

namespace DemoMVC.Controllers;

[Authorize]
public class StudentController : Controller
{
    private readonly ApplicationDbContext _context;
    private ExcelProcess _excelProcess = new ExcelProcess();

    public StudentController(ApplicationDbContext context)
    {
        _context = context;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 10)
    {
        return View(await GetStudentsPageAsync(search, page, pageSize));
    }

    [AllowAnonymous]
    public async Task<IActionResult> Table(string? search, int page = 1, int pageSize = 10)
    {
        return PartialView("_StudentTable", await GetStudentsPageAsync(search, page, pageSize));
    }

    private async Task<PagedResult<Student>> GetStudentsPageAsync(
        string? search,
        int page,
        int pageSize)
    {
        search = search?.Trim() ?? string.Empty;
        pageSize = pageSize is 10 or 20 or 50 ? pageSize : 10;

        var query = _context.Student
            .AsNoTracking()
            .Include(student => student.Department)
            .AsQueryable();

        if (search.Length > 0)
        {
            query = query.Where(student =>
                student.StudentCode.Contains(search) ||
                student.FullName.Contains(search) ||
                student.Email.Contains(search) ||
                (student.Address != null && student.Address.Contains(search)) ||
                (student.Department != null && student.Department.Name.Contains(search)));
        }

        var totalCount = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);

        var students = await query
            .OrderBy(student => student.StudentCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<Student>
        {
            Items = students,
            SearchTerm = search,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(string? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        var student = await _context.Student
            .AsNoTracking()
            .Include(item => item.Department)
            .FirstOrDefaultAsync(item => item.StudentCode == id);
        return student is null ? NotFound() : PartialView("_Details", student);
    }

    [Authorize(Policy = SystemPermissions.StudentCreate)]
    public async Task<IActionResult> Create()
    {
        await PopulateDepartmentsAsync();
        return PartialView("_Create", new Student { AdmissionYear = DateTime.Now.Year });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = SystemPermissions.StudentCreate)]
    public async Task<IActionResult> Create(
        [Bind("FullName,Address,Email,AdmissionYear,TrainingSystemCode,MajorCode,DepartmentCode")]
        Student student)
    {
        ModelState.Remove(nameof(student.StudentCode));

        if (!await _context.Departments.AnyAsync(
                department => department.DepartmentCode == student.DepartmentCode))
        {
            ModelState.AddModelError(
                nameof(student.DepartmentCode),
                "Vui lòng chọn một khoa hợp lệ.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateDepartmentsAsync();
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView("_Create", student);
        }

        var prefix = $"{student.AdmissionYear % 100:00}" +
                     $"{student.TrainingSystemCode}{student.MajorCode}";
        var existingCodes = await _context.Student
            .Where(item => item.StudentCode.StartsWith(prefix))
            .Select(item => item.StudentCode)
            .ToListAsync();
        var lastSequence = existingCodes
            .Select(code => int.TryParse(code.AsSpan(prefix.Length), out var sequence)
                ? sequence
                : 0)
            .DefaultIfEmpty(0)
            .Max();

        if (lastSequence >= 9999)
        {
            ModelState.AddModelError(
                string.Empty,
                $"Mã sinh viên với tiền tố {prefix} đã vượt quá 4 chữ số thứ tự.");
            await PopulateDepartmentsAsync();
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView("_Create", student);
        }

        student.StudentCode = $"{prefix}{lastSequence + 1:0000}";
        _context.Student.Add(student);
        await _context.SaveChangesAsync();

        return Json(new
        {
            message = $"Đã thêm sinh viên với mã {student.StudentCode}."
        });
    }

    [Authorize(Policy = SystemPermissions.StudentEdit)]
    public async Task<IActionResult> Edit(string? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        var student = await _context.Student.FindAsync(id);
        if (student is null)
        {
            return NotFound();
        }

        await PopulateDepartmentsAsync();
        return PartialView("_Edit", student);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = SystemPermissions.StudentEdit)]
    public async Task<IActionResult> Edit(
        string id,
        [Bind("StudentCode,FullName,Address,Email,AdmissionYear,TrainingSystemCode,MajorCode,DepartmentCode")]
        Student input)
    {
        if (id != input.StudentCode)
        {
            return NotFound();
        }

        var student = await _context.Student.FindAsync(id);
        if (student is null)
        {
            return NotFound();
        }

        if (!await _context.Departments.AnyAsync(
                department => department.DepartmentCode == input.DepartmentCode))
        {
            ModelState.AddModelError(
                nameof(input.DepartmentCode),
                "Vui lòng chọn một khoa hợp lệ.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateDepartmentsAsync();
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return PartialView("_Edit", input);
        }

        student.FullName = input.FullName;
        student.Address = input.Address;
        student.Email = input.Email;
        student.DepartmentCode = input.DepartmentCode;
        await _context.SaveChangesAsync();

        return Json(new { message = "Đã cập nhật thông tin sinh viên." });
    }

    [Authorize(Policy = SystemPermissions.StudentDelete)]
    public async Task<IActionResult> Delete(string? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        var student = await _context.Student
            .AsNoTracking()
            .Include(item => item.Department)
            .FirstOrDefaultAsync(item => item.StudentCode == id);
        return student is null ? NotFound() : PartialView("_Delete", student);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = SystemPermissions.StudentDelete)]
    public async Task<IActionResult> DeleteConfirmed(string id)
    {
        var student = await _context.Student.FindAsync(id);
        if (student is null)
        {
            return NotFound();
        }

        _context.Student.Remove(student);
        await _context.SaveChangesAsync();
        return Json(new { message = "Đã xóa sinh viên." });
    }

    [HttpGet]
    [Authorize(Policy = SystemPermissions.StudentImport)]
    public IActionResult Upload()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = SystemPermissions.StudentImport)]
    public async Task<IActionResult> Upload(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            ModelState.AddModelError("", "Please choose excel file to upload!");
            return View();
        }

        string fileExtension = Path.GetExtension(file.FileName);
        if (!string.Equals(fileExtension, ".xls", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(fileExtension, ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("", "Please choose excel file to upload!");
            return View();
        }

        var fileName = DateTime.Now.ToString("yyyyMMdd_HHmmss") + fileExtension;
        var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "Excels");
        if (!Directory.Exists(uploadsFolder))
        {
            Directory.CreateDirectory(uploadsFolder);
        }

        var fileLocation = Path.Combine(uploadsFolder, fileName);
        using (var stream = new FileStream(fileLocation, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        var dt = _excelProcess.ExcelToDataTable(fileLocation);

        var validDepartments = await _context.Departments
            .AsNoTracking()
            .Select(d => d.DepartmentCode)
            .ToDictionaryAsync(code => code, code => code, StringComparer.OrdinalIgnoreCase);
        var defaultDepartment = validDepartments.ContainsKey("CNTT")
            ? "CNTT"
            : validDepartments.Values.FirstOrDefault() ?? "CNTT";

        var existingCodes = (await _context.Student
                .AsNoTracking()
                .Select(s => s.StudentCode)
                .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        bool hasStudentCodeColumn = dt.Columns.Contains("StudentCode") || dt.Columns.Count >= 8;
        int offset = hasStudentCodeColumn ? 1 : 0;
        int importedCount = 0;

        for (int i = 0; i < dt.Rows.Count; i++)
        {
            var row = dt.Rows[i];

            string rawStudentCode = hasStudentCodeColumn
                ? GetCellValue(dt, row, "StudentCode", 0)
                : string.Empty;
            string fullName = GetCellValue(dt, row, "FullName", 0 + offset);
            string email = GetCellValue(dt, row, "Email", 1 + offset);
            string address = GetCellValue(dt, row, "Address", 2 + offset);
            string admissionYearText = GetCellValue(dt, row, "AdmissionYear", 3 + offset);
            string trainingSystemCode = NormalizeTwoDigitCode(
                GetCellValue(dt, row, "TrainingSystemCode", 4 + offset),
                defaultCode: "21");
            string majorCode = NormalizeTwoDigitCode(
                GetCellValue(dt, row, "MajorCode", 5 + offset),
                defaultCode: "05");
            string rawDepartmentCode = GetCellValue(dt, row, "DepartmentCode", 6 + offset);

            if (string.IsNullOrWhiteSpace(fullName) && string.IsNullOrWhiteSpace(email))
            {
                continue;
            }

            // Bỏ qua dòng có mã sinh viên đã tồn tại để tránh lỗi trùng khóa chính khi re-upload file đã export
            if (!string.IsNullOrWhiteSpace(rawStudentCode) && existingCodes.Contains(rawStudentCode))
            {
                continue;
            }

            if (!int.TryParse(admissionYearText, out int admissionYear) ||
                admissionYear < 2000 ||
                admissionYear > 2099)
            {
                admissionYear = DateTime.Now.Year;
            }

            string departmentCode = !string.IsNullOrWhiteSpace(rawDepartmentCode) &&
                                    validDepartments.TryGetValue(rawDepartmentCode, out var matchedDept)
                ? matchedDept
                : defaultDepartment;

            string studentCode = rawStudentCode;
            if (string.IsNullOrWhiteSpace(studentCode))
            {
                string prefix = $"{admissionYear % 100:00}{trainingSystemCode}{majorCode}";
                studentCode = GenerateNextStudentCode(prefix, existingCodes);
            }

            existingCodes.Add(studentCode);

            var student = new Student
            {
                StudentCode = studentCode,
                FullName = fullName,
                Email = email,
                Address = string.IsNullOrWhiteSpace(address) ? null : address,
                AdmissionYear = admissionYear,
                TrainingSystemCode = trainingSystemCode,
                MajorCode = majorCode,
                DepartmentCode = departmentCode
            };

            _context.Add(student);
            importedCount++;
        }

        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Đã import thành công {importedCount} sinh viên từ file Excel.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = SystemPermissions.StudentExport)]
    public IActionResult Download()
    {
        ExcelProcess.EnsureLicenseConfigured();
        var fileName = "StudentList.xlsx";

        using (ExcelPackage excelPackage = new ExcelPackage())
        {
            ExcelWorksheet worksheet = excelPackage.Workbook.Worksheets.Add("Sheet 1");

            worksheet.Cells["A1"].Value = "StudentCode";
            worksheet.Cells["B1"].Value = "FullName";
            worksheet.Cells["C1"].Value = "Email";
            worksheet.Cells["D1"].Value = "Address";
            worksheet.Cells["E1"].Value = "AdmissionYear";
            worksheet.Cells["F1"].Value = "TrainingSystemCode";
            worksheet.Cells["G1"].Value = "MajorCode";
            worksheet.Cells["H1"].Value = "DepartmentCode";

            var studentList = _context.Student
                .AsNoTracking()
                .OrderBy(s => s.StudentCode)
                .Select(s => new
                {
                    s.StudentCode,
                    s.FullName,
                    s.Email,
                    Address = s.Address ?? string.Empty,
                    s.AdmissionYear,
                    s.TrainingSystemCode,
                    s.MajorCode,
                    s.DepartmentCode
                })
                .ToList();

            if (studentList.Count > 0)
            {
                worksheet.Cells["A2"].LoadFromCollection(studentList);
            }

            var stream = new MemoryStream(excelPackage.GetAsByteArray());
            return File(
                stream,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }
    }

    private static string GetCellValue(DataTable dt, DataRow row, string columnName, int fallbackIndex)
    {
        if (dt.Columns.Contains(columnName))
        {
            return row[columnName]?.ToString()?.Trim() ?? string.Empty;
        }

        if (fallbackIndex >= 0 && fallbackIndex < dt.Columns.Count)
        {
            return row[fallbackIndex]?.ToString()?.Trim() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string NormalizeTwoDigitCode(string rawValue, string defaultCode)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return defaultCode;
        }

        string trimmed = rawValue.Trim();
        if (trimmed.Length == 1 && char.IsDigit(trimmed[0]))
        {
            return trimmed.PadLeft(2, '0');
        }

        return trimmed.Length == 2 && trimmed.All(char.IsDigit)
            ? trimmed
            : defaultCode;
    }

    private static string GenerateNextStudentCode(string prefix, HashSet<string> existingCodes)
    {
        int lastSequence = existingCodes
            .Where(code => code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                           code.Length > prefix.Length)
            .Select(code => int.TryParse(code.AsSpan(prefix.Length), out var seq) ? seq : 0)
            .DefaultIfEmpty(0)
            .Max();

        return $"{prefix}{lastSequence + 1:0000}";
    }

    private async Task PopulateDepartmentsAsync()
    {
        ViewData["DepartmentCode"] = new SelectList(
            await _context.Departments
                .AsNoTracking()
                .OrderBy(department => department.Name)
                .ToListAsync(),
            nameof(Department.DepartmentCode),
            nameof(Department.Name));
    }
}

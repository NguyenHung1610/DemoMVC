using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Models.Process;

namespace DemoMVC.Controllers
{
    // Cấp độ 1: [Authorize] ở mức Controller kết hợp [AllowAnonymous] cho Index/Details
    [Authorize]
    public class ProductController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ProductController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: Product
        [AllowAnonymous]
        public async Task<IActionResult> Index(
            string? search,
            int page = 1,
            int pageSize = 10)
        {
            search = search?.Trim() ?? string.Empty;
            pageSize = pageSize is 10 or 20 or 50 ? pageSize : 10;

            var query = _context.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .AsQueryable();

            if (search.Length > 0)
            {
                query = query.Where(product =>
                    (product.ProductId != null && product.ProductId.Contains(search)) ||
                    product.Name.Contains(search) ||
                    (product.Category != null &&
                     product.Category.CategoryName != null &&
                     product.Category.CategoryName.Contains(search)));
            }

            var totalCount = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            var products = await query
                .OrderBy(product => product.ProductId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return View(new PagedResult<Product>
            {
                Items = products,
                SearchTerm = search,
                Page = page,
                PageSize = pageSize,
                TotalCount = totalCount
            });
        }

        // GET: Product/Details/2610050001
        [AllowAnonymous]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return NotFound();
            }

            var product = await _context.Products
                .Include(p => p.Category)
                .FirstOrDefaultAsync(p => p.ProductId == id);

            if (product == null)
            {
                return NotFound();
            }

            return View(product);
        }

        // GET: Product/Create — Cấp độ 5: SystemPermissions (Role Claim)
        [Authorize(Policy = SystemPermissions.ProductCreate)]
        public IActionResult Create()
        {
            // 1. Load danh sách Category ra DropDownList
            ViewData["CategoryId"] = new SelectList(_context.Categories, "CategoryId", "CategoryName");

            // 2. TUẬT TOÁN SINH MÃ TỰ ĐỘNG (Dạng: 2610050001)
            string prefix = "261005";
            string newProductId = "";

            var lastProduct = _context.Products
                .Where(p => p.ProductId != null && p.ProductId.StartsWith(prefix))
                .OrderByDescending(p => p.ProductId)
                .FirstOrDefault();

            if (lastProduct?.ProductId == null)
            {
                newProductId = prefix + "0001";
            }
            else
            {
                // Tách 4 số cuối ra để tăng lên 1
                string lastNumberStr = lastProduct.ProductId.Substring(prefix.Length);
                if (int.TryParse(lastNumberStr, out int lastNumber))
                {
                    int nextNumber = lastNumber + 1;
                    newProductId = prefix + nextNumber.ToString("D4");
                }
                else
                {
                    newProductId = prefix + "0001";
                }
            }

            // Gán mã tự động sinh vào Model gửi ra View
            var product = new Product { ProductId = newProductId };
            return View(product);
        }

        // POST: Product/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.ProductCreate)]
        public async Task<IActionResult> Create(Product product)
        {
            if (ModelState.IsValid)
            {
                _context.Products.Add(product);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Thêm sản phẩm thành công!";
                return RedirectToAction(nameof(Index));
            }

            // Nếu dữ liệu lỗi, nạp lại danh sách Category cho DropdownList
            ViewData["CategoryId"] = new SelectList(_context.Categories, "CategoryId", "CategoryName", product.CategoryId);
            return View(product);
        }

        // GET: Product/Edit/2610050001 — Cấp độ 5: SystemPermissions (Role Claim)
        [Authorize(Policy = SystemPermissions.ProductEdit)]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return NotFound();
            }

            var product = await _context.Products.FindAsync(id);

            if (product == null)
            {
                return NotFound();
            }

            ViewData["CategoryId"] = new SelectList(_context.Categories, "CategoryId", "CategoryName", product.CategoryId);
            return View(product);
        }

        // POST: Product/Edit/2610050001
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.ProductEdit)]
        public async Task<IActionResult> Edit(string id, Product product)
        {
            if (id != product.ProductId)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                _context.Products.Update(product);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Cập nhật sản phẩm thành công!";
                return RedirectToAction(nameof(Index));
            }

            ViewData["CategoryId"] = new SelectList(_context.Categories, "CategoryId", "CategoryName", product.CategoryId);
            return View(product);
        }

        // GET: Product/Delete/2610050001 — Cấp độ 2: Phân quyền theo Role
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return NotFound();
            }

            var product = await _context.Products
                .Include(p => p.Category)
                .FirstOrDefaultAsync(p => p.ProductId == id);

            if (product == null)
            {
                return NotFound();
            }

            return View(product);
        }

        // POST: Product/Delete/2610050001
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var product = await _context.Products.FindAsync(id);

            if (product != null)
            {
                _context.Products.Remove(product);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Xóa sản phẩm thành công!";
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Product/Upload — Cấp độ 3: Phân quyền theo User Claim (Policy "CanUploadProduct")
        [Authorize(Policy = "CanUploadProduct")]
        public IActionResult Upload()
        {
            return View();
        }

        // POST: Product/Upload
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "CanUploadProduct")]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            if (file != null)
            {
                string fileExtension = Path.GetExtension(file.FileName);
                if (fileExtension != ".xls" && fileExtension != ".xlsx")
                {
                    ModelState.AddModelError("", "Vui lòng chọn file Excel để tải lên!");
                }
                else
                {
                    // Đổi tên file để tránh trùng lặp
                    var fileName = DateTime.Now.ToString("yyyyMMddHHmmss") + fileExtension;
                    var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "Excels");

                    if (!Directory.Exists(uploadsFolder))
                    {
                        Directory.CreateDirectory(uploadsFolder);
                    }

                    var filePath = Path.Combine(uploadsFolder, fileName);
                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await file.CopyToAsync(stream);
                    }

                    TempData["SuccessMessage"] = "Tải file Excel lên máy chủ thành công!";
                }
            }

            return View();
        }
    }
}
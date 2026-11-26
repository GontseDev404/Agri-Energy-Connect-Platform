using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using ST10038937_prog7311_poe1.Data;
using ST10038937_prog7311_poe1.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Rendering;
using ST10038937_prog7311_poe1.Services;
using Microsoft.Extensions.Caching.Memory;

namespace ST10038937_prog7311_poe1.Controllers
{
    [Authorize]
    public class ProductController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        private readonly Services.ProductNotifier _productNotifier;
        private readonly IAuditService _auditService;
        private readonly IMemoryCache _cache;

        public ProductController(ApplicationDbContext context, UserManager<ApplicationUser> userManager, Services.ProductNotifier productNotifier, IAuditService auditService, IMemoryCache cache)
        {
            _context = context;
            _userManager = userManager;
            _productNotifier = productNotifier;
            _auditService = auditService;
            _cache = cache;
        }

        // GET: Product
        public async Task<IActionResult> Index(int? farmerId, string? category, DateTime? startDate, DateTime? endDate, string? search)
        {
            var user = await _userManager.GetUserAsync(User);
            var effectiveFarmerId = farmerId;

            // A farmer's catalogue is their own, even if the query string names somebody else.
            if (IsFarmerOnly())
            {
                if (user == null)
                {
                    return Forbid();
                }
                var owner = await _context.Farmers.AsNoTracking().FirstOrDefaultAsync(f => f.UserId == user.Id);
                if (owner == null)
                {
                    return NotFound("Farmer profile not found");
                }
                effectiveFarmerId = owner.FarmerId;
            }
            
            // Build a cache key based on all filter parameters and user role
            string cacheKey = $"products_{effectiveFarmerId}_{category}_{startDate}_{endDate}_{search}_{User.Identity?.Name}_{User.IsInRole("Farmer")}_{User.IsInRole("Employee")}_{User.IsInRole("Admin")}";
            if (!_cache.TryGetValue(cacheKey, out List<Product>? products))
            {
                // Create query
                var productsQuery = _context.Products.Include(p => p.Farmer).AsNoTracking().AsQueryable();
                
                if (effectiveFarmerId.HasValue)
                {
                    productsQuery = productsQuery.Where(p => p.FarmerId == effectiveFarmerId);
                }
                
                // Apply category filter if specified
                if (!string.IsNullOrEmpty(category))
                {
                    productsQuery = productsQuery.Where(p => p.Category == category);
                }
                
                // Apply date range filter if specified
                if (startDate.HasValue)
                {
                    productsQuery = productsQuery.Where(p => p.ProductionDate >= startDate.Value);
                }
                
                if (endDate.HasValue)
                {
                    productsQuery = productsQuery.Where(p => p.ProductionDate <= endDate.Value);
                }
                // Add search filter
                if (!string.IsNullOrWhiteSpace(search))
                {
                    productsQuery = productsQuery.Where(p => p.Name.Contains(search) || p.Description.Contains(search));
                }
                
                products = await productsQuery.ToListAsync();
                // Cache for 1 minute
                _cache.Set(cacheKey, products, TimeSpan.FromMinutes(1));
            }
            
            // Get available categories for filter dropdown
            ViewBag.Categories = await _context.Products.AsNoTracking().Select(p => p.Category).Distinct().ToListAsync();
            
            // For employees, get farmers for filter dropdown
            if (User.IsInRole("Employee") || User.IsInRole("Admin"))
            {
                ViewBag.Farmers = new SelectList(await _context.Farmers.AsNoTracking().ToListAsync(), "FarmerId", "Name");
            }
            
            // Set filter values for the view
            ViewBag.SelectedFarmerId = effectiveFarmerId;
            ViewBag.SelectedCategory = category;
            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            ViewBag.Search = search;
            
            return View(products ?? new List<Product>());
        }

        // GET: Product/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var product = await _context.Products
                .Include(p => p.Farmer)
                .FirstOrDefaultAsync(m => m.ProductId == id);
                
            if (product == null)
            {
                return NotFound();
            }
            
            // Farmers only see their own products. Staff can review the catalogue.
            if (IsFarmerOnly())
            {
                var user = await _userManager.GetUserAsync(User);
                if (user == null || !await CanManageStoredProductAsync(user, product))
                {
                    return Forbid();
                }
            }

            return View(product);
        }

        // GET: Product/Create
        [Authorize(Roles = "Farmer,Admin")]
        public async Task<IActionResult> Create()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Forbid();
            }
            var farmer = await _context.Farmers.FirstOrDefaultAsync(f => f.UserId == user.Id);
            
            if (farmer == null)
            {
                return NotFound("Farmer profile not found");
            }
            
            ViewBag.FarmerId = farmer.FarmerId;
            ViewBag.FarmerName = farmer.Name;
            
            return View();
        }

        // POST: Product/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Farmer,Admin")]
        public async Task<IActionResult> Create([Bind("Name,Category,ProductionDate,Price,Description,QuantityAvailable")] Product product)
        {
            // Ownership comes from the signed-in farmer. A posted farmer id is ignored.
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Forbid();
            }
            var farmer = await _context.Farmers.FirstOrDefaultAsync(f => f.UserId == user.Id);
            
            if (farmer == null)
            {
                return Forbid();
            }

            product.FarmerId = farmer.FarmerId;
            
            if (ModelState.IsValid)
            {
                _context.Add(product);
                await _context.SaveChangesAsync();
                // Audit log
                await _auditService.LogActionAsync(user.Id, "Create Product", $"Product ID: {product.ProductId}, Name: {product.Name}");
                _productNotifier.NotifyProductCreated(product);
                return RedirectToAction(nameof(Index));
            }
            
            ViewBag.FarmerId = farmer.FarmerId;
            ViewBag.FarmerName = farmer.Name;
            
            return View(product);
        }

        // GET: Product/Edit/5
        [Authorize(Roles = "Farmer,Admin")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var product = await _context.Products.FindAsync(id);
            if (product == null)
            {
                return NotFound();
            }
            
            var user = await _userManager.GetUserAsync(User);
            if (user == null || !await CanManageStoredProductAsync(user, product))
            {
                return Forbid();
            }

            var owner = await _context.Farmers.AsNoTracking().FirstOrDefaultAsync(f => f.FarmerId == product.FarmerId);
            ViewBag.FarmerId = product.FarmerId;
            ViewBag.FarmerName = owner?.Name;
            
            return View(product);
        }

        // POST: Product/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Farmer,Admin")]
        public async Task<IActionResult> Edit(int id, [Bind("ProductId,Name,Category,ProductionDate,Price,Description,QuantityAvailable")] Product product)
        {
            if (id != product.ProductId)
            {
                return NotFound();
            }

            var existing = await _context.Products.FirstOrDefaultAsync(p => p.ProductId == id);
            if (existing == null)
            {
                return NotFound();
            }
            
            // Compare the stored owner with the signed-in user. A posted farmer id cannot take over a listing.
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Forbid();
            }
            if (!await CanManageStoredProductAsync(user, existing))
            {
                return Forbid();
            }

            if (ModelState.IsValid)
            {
                existing.Name = product.Name;
                existing.Category = product.Category;
                existing.ProductionDate = product.ProductionDate;
                existing.Price = product.Price;
                existing.Description = product.Description;
                existing.QuantityAvailable = product.QuantityAvailable;

                await _context.SaveChangesAsync();
                await _auditService.LogActionAsync(user.Id, "Edit Product", $"Product ID: {existing.ProductId}, Name: {existing.Name}");
                return RedirectToAction(nameof(Index));
            }

            var owner = await _context.Farmers.AsNoTracking().FirstOrDefaultAsync(f => f.FarmerId == existing.FarmerId);
            ViewBag.FarmerId = existing.FarmerId;
            ViewBag.FarmerName = owner?.Name;
            product.FarmerId = existing.FarmerId;
            
            return View(product);
        }

        // GET: Product/Delete/5
        [Authorize(Roles = "Farmer,Admin")]
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var product = await _context.Products
                .Include(p => p.Farmer)
                .FirstOrDefaultAsync(m => m.ProductId == id);
                
            if (product == null)
            {
                return NotFound();
            }
            
            var user = await _userManager.GetUserAsync(User);
            if (user == null || !await CanManageStoredProductAsync(user, product))
            {
                return Forbid();
            }

            return View(product);
        }

        // POST: Product/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Farmer,Admin")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var product = await _context.Products.FindAsync(id);
            
            if (product != null)
            {
                var user = await _userManager.GetUserAsync(User);
                if (user == null || !await CanManageStoredProductAsync(user, product))
                {
                    return Forbid();
                }
                
                                var productName = product.Name;
                var productId = product.ProductId;
                _context.Products.Remove(product);
                await _context.SaveChangesAsync();
                await _auditService.LogActionAsync(user.Id, "Delete Product", $"Product ID: {productId}, Name: {productName}");
            }
            
            return RedirectToAction(nameof(Index));
        }

        private bool ProductExists(int id)
        {
            return _context.Products.Any(e => e.ProductId == id);
        }

        private bool IsFarmerOnly()
        {
            return User.IsInRole("Farmer") && !User.IsInRole("Admin") && !User.IsInRole("Employee");
        }

        private async Task<bool> CanManageStoredProductAsync(ApplicationUser user, Product existing)
        {
            if (User.IsInRole("Admin"))
            {
                return true;
            }

            var farmer = await _context.Farmers.AsNoTracking().FirstOrDefaultAsync(f => f.UserId == user.Id);
            return farmer != null && existing.FarmerId == farmer.FarmerId;
        }
    }
}

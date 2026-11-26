using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ST10038937_prog7311_poe1.Models;
using ST10038937_prog7311_poe1.Services;
using System.ComponentModel.DataAnnotations;

namespace ST10038937_prog7311_poe1.Controllers
{
    [Authorize(Roles = "Admin")]
    public class StaffController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IAuditService _auditService;

        public StaffController(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IAuditService auditService)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _auditService = auditService;
        }

        [HttpGet]
        public IActionResult Invite()
        {
            return View(new InviteStaffViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Invite(InviteStaffViewModel model)
        {
            if (!string.Equals(model.Role, "Employee", StringComparison.Ordinal) &&
                !string.Equals(model.Role, "Admin", StringComparison.Ordinal))
            {
                ModelState.AddModelError(nameof(model.Role), "Choose Employee or Admin. Farmers register themselves.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var existing = await _userManager.FindByEmailAsync(model.Email);
            if (existing != null)
            {
                ModelState.AddModelError(nameof(model.Email), "An account with this email already exists.");
                return View(model);
            }

            if (!await _roleManager.RoleExistsAsync(model.Role))
            {
                await _roleManager.CreateAsync(new IdentityRole(model.Role));
            }

            var user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                EmailConfirmed = true,
                FirstName = model.FirstName,
                LastName = model.LastName,
                UserRole = model.Role
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
                return View(model);
            }

            await _userManager.AddToRoleAsync(user, model.Role);

            var admin = await _userManager.GetUserAsync(User);
            if (admin != null)
            {
                await _auditService.LogActionAsync(admin.Id, "Invite Staff", $"Email: {model.Email}, Role: {model.Role}");
            }

            TempData["SuccessMessage"] = $"{model.Role} account created for {model.Email}. Share the password with them through a channel you trust. This prototype does not send email.";
            return RedirectToAction(nameof(Invite));
        }
    }

    public class InviteStaffViewModel
    {
        [Required]
        [Display(Name = "First name")]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Last name")]
        public string LastName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(100, MinimumLength = 8)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        public string Role { get; set; } = "Employee";
    }
}

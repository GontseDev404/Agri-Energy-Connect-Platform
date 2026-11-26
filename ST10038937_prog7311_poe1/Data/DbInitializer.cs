using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ST10038937_prog7311_poe1.Models;

namespace ST10038937_prog7311_poe1.Data
{
    public static class DbInitializer
    {
        public const string AdminEmail = "admin@agrienergy.com";
        public const string AdminPassword = "Admin123!";
        public const string EmployeeEmail = "employee@agrienergy.com";
        public const string EmployeePassword = "Employee1!";
        public const string FarmerPassword = "Farmer1!";

        public static async Task Initialize(IServiceProvider serviceProvider, UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager)
        {
            using var context = new ApplicationDbContext(
                serviceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>());

            // Create the local SQLite file from the current model. The file is not part of the repository.
            context.Database.EnsureCreated();

            foreach (var role in new[] { "Farmer", "Employee", "Admin" })
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    var roleResult = await roleManager.CreateAsync(new IdentityRole(role));
                    if (!roleResult.Succeeded)
                    {
                        throw new InvalidOperationException($"Could not create the {role} role: {FormatErrors(roleResult)}");
                    }
                }
            }

            await EnsureUserAsync(userManager, AdminEmail, AdminPassword, "System", "Administrator", "Admin");
            await EnsureUserAsync(userManager, EmployeeEmail, EmployeePassword, "Amahle", "Dlamini", "Employee");

            if (!await context.Farmers.AnyAsync())
            {
                var farmers = new[]
                {
                    new { Email = "john@farm.com", First = "John", Last = "Smith", Farm = "Smith Family Farm", Phone = "+27 82 555 0101", Address = "14 Fictional Ridge, Paarl" },
                    new { Email = "sarah@greenfarm.com", First = "Sarah", Last = "Johnson", Farm = "Green Valley Farm", Phone = "+27 83 555 0142", Address = "8 Example Lane, Stellenbosch" },
                    new { Email = "michael@organicfarm.com", First = "Michael", Last = "Brown", Farm = "Organic Harvest Farm", Phone = "+27 71 555 0190", Address = "22 Sample Road, Ceres" }
                };

                var catalogue = new (string Category, string Name, decimal Price, int Quantity)[]
                {
                    ("Vegetables", "Carrots", 18.50m, 40),
                    ("Fruits", "Naartjies", 25.00m, 30),
                    ("Dairy", "Amasi", 16.00m, 20),
                    ("Grains", "Maize meal", 42.00m, 15)
                };

                for (var i = 0; i < farmers.Length; i++)
                {
                    var sample = farmers[i];
                    var user = await EnsureUserAsync(userManager, sample.Email, FarmerPassword, sample.First, sample.Last, "Farmer");
                    var profile = new Farmer
                    {
                        Name = $"{sample.First} {sample.Last}",
                        FarmName = sample.Farm,
                        Address = sample.Address,
                        PhoneNumber = sample.Phone,
                        Email = sample.Email,
                        UserId = user.Id
                    };
                    context.Farmers.Add(profile);
                    await context.SaveChangesAsync();

                    // Fixed fictional catalogue so a fresh database always has products, including id 1.
                    var item = catalogue[i % catalogue.Length];
                    context.Products.Add(new Product
                    {
                        Name = item.Name,
                        Category = item.Category,
                        ProductionDate = new DateTime(2026, 3, 1).AddDays(i * 7),
                        Price = item.Price,
                        Description = $"Fictional {item.Name} from {sample.Farm}. Not a real listing.",
                        QuantityAvailable = item.Quantity,
                        FarmerId = profile.FarmerId
                    });
                    context.Products.Add(new Product
                    {
                        Name = "Green beans",
                        Category = "Vegetables",
                        ProductionDate = new DateTime(2026, 3, 15).AddDays(i),
                        Price = 22.00m + i,
                        Description = $"Fictional green beans from {sample.Farm}.",
                        QuantityAvailable = 12 + i,
                        FarmerId = profile.FarmerId
                    });
                    await context.SaveChangesAsync();
                }
            }
        }

        private static async Task<ApplicationUser> EnsureUserAsync(
            UserManager<ApplicationUser> userManager,
            string email,
            string password,
            string firstName,
            string lastName,
            string role)
        {
            var existing = await userManager.FindByEmailAsync(email);
            if (existing != null)
            {
                if (!await userManager.IsInRoleAsync(existing, role))
                {
                    await userManager.AddToRoleAsync(existing, role);
                }
                return existing;
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FirstName = firstName,
                LastName = lastName,
                UserRole = role
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Could not create local user {email}: {FormatErrors(result)}");
            }

            var roleResult = await userManager.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException($"Could not assign {role} to {email}: {FormatErrors(roleResult)}");
            }

            return user;
        }

        private static string FormatErrors(IdentityResult result)
        {
            return string.Join("; ", result.Errors.Select(error => error.Description));
        }
    }
}

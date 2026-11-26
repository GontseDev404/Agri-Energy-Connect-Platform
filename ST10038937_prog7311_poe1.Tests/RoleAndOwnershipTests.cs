using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using ST10038937_prog7311_poe1.Controllers;
using ST10038937_prog7311_poe1.Data;
using ST10038937_prog7311_poe1.Models;
using ST10038937_prog7311_poe1.Services;

public class RoleAndOwnershipTests
{
    [Fact]
    public async Task Edit_RejectsTakeover_WhenPostedFarmerIdBelongsToTheCaller()
    {
        await using var context = CreateContext(nameof(Edit_RejectsTakeover_WhenPostedFarmerIdBelongsToTheCaller));
        var owner = new Farmer { FarmerId = 2, Name = "Owner Farmer", FarmName = "Owner Farm", Email = "owner@farm.test", UserId = "owner-user" };
        var attacker = new Farmer { FarmerId = 1, Name = "Attacker Farmer", FarmName = "Attacker Farm", Email = "attacker@farm.test", UserId = "attacker-user" };
        context.Farmers.AddRange(attacker, owner);
        context.Products.Add(new Product
        {
            ProductId = 10,
            Name = "Original listing",
            Category = "Vegetables",
            ProductionDate = new DateTime(2026, 3, 1),
            Price = 10,
            QuantityAvailable = 4,
            FarmerId = owner.FarmerId
        });
        await context.SaveChangesAsync();

        var controller = CreateProductController(context, "attacker-user", "Farmer");
        var posted = new Product
        {
            ProductId = 10,
            Name = "Stolen listing",
            Category = "Vegetables",
            ProductionDate = new DateTime(2026, 3, 1),
            Price = 10,
            QuantityAvailable = 4,
            FarmerId = attacker.FarmerId
        };

        var result = await controller.Edit(10, posted);

        Assert.IsType<ForbidResult>(result);
        var stored = await context.Products.SingleAsync(p => p.ProductId == 10);
        Assert.Equal("Original listing", stored.Name);
        Assert.Equal(owner.FarmerId, stored.FarmerId);
    }

    [Fact]
    public async Task Edit_KeepsStoredOwner_WhenCallerPostsAnotherFarmerId()
    {
        await using var context = CreateContext(nameof(Edit_KeepsStoredOwner_WhenCallerPostsAnotherFarmerId));
        var owner = new Farmer { FarmerId = 1, Name = "Owner Farmer", FarmName = "Owner Farm", Email = "owner@farm.test", UserId = "owner-user" };
        context.Farmers.Add(owner);
        context.Products.Add(new Product
        {
            ProductId = 11,
            Name = "Beans",
            Category = "Vegetables",
            ProductionDate = new DateTime(2026, 3, 1),
            Price = 12,
            QuantityAvailable = 6,
            FarmerId = owner.FarmerId
        });
        await context.SaveChangesAsync();

        var controller = CreateProductController(context, "owner-user", "Farmer");
        var posted = new Product
        {
            ProductId = 11,
            Name = "Updated beans",
            Category = "Vegetables",
            ProductionDate = new DateTime(2026, 4, 1),
            Price = 15,
            QuantityAvailable = 8,
            FarmerId = 99
        };

        var result = await controller.Edit(11, posted);

        Assert.IsType<RedirectToActionResult>(result);
        var stored = await context.Products.SingleAsync(p => p.ProductId == 11);
        Assert.Equal("Updated beans", stored.Name);
        Assert.Equal(owner.FarmerId, stored.FarmerId);
    }

    [Fact]
    public async Task Create_AssignsTheAuthenticatedFarmer()
    {
        await using var context = CreateContext(nameof(Create_AssignsTheAuthenticatedFarmer));
        context.Farmers.Add(new Farmer { FarmerId = 5, Name = "Naledi Farmer", FarmName = "Naledi Farm", Email = "naledi@farm.test", UserId = "naledi-user" });
        await context.SaveChangesAsync();

        var controller = CreateProductController(context, "naledi-user", "Farmer");
        var posted = new Product
        {
            Name = "Maize",
            Category = "Grains",
            ProductionDate = new DateTime(2026, 3, 2),
            Price = 40,
            QuantityAvailable = 9,
            Description = "Fictional maize",
            FarmerId = 99
        };

        var result = await controller.Create(posted);

        Assert.IsType<RedirectToActionResult>(result);
        var stored = await context.Products.SingleAsync();
        Assert.Equal(5, stored.FarmerId);
        Assert.Equal("Maize", stored.Name);
    }

    [Fact]
    public async Task Index_IgnoresAnotherFarmersPostedId()
    {
        await using var context = CreateContext(nameof(Index_IgnoresAnotherFarmersPostedId));
        context.Farmers.AddRange(
            new Farmer { FarmerId = 1, Name = "Caller", FarmName = "Caller Farm", Email = "caller@farm.test", UserId = "caller-user" },
            new Farmer { FarmerId = 2, Name = "Other", FarmName = "Other Farm", Email = "other@farm.test", UserId = "other-user" });
        context.Products.AddRange(
            new Product { Name = "Own carrots", Category = "Vegetables", ProductionDate = new DateTime(2026, 3, 1), Price = 10, QuantityAvailable = 1, FarmerId = 1 },
            new Product { Name = "Other apples", Category = "Fruits", ProductionDate = new DateTime(2026, 3, 1), Price = 10, QuantityAvailable = 1, FarmerId = 2 });
        await context.SaveChangesAsync();

        var controller = CreateProductController(context, "caller-user", "Farmer");
        var result = await controller.Index(2, null, null, null, null);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsAssignableFrom<IEnumerable<Product>>(view.Model);
        Assert.Equal(new[] { "Own carrots" }, model.Select(p => p.Name).ToArray());
    }

    [Fact]
    public async Task FarmerEdit_DoesNotReassignUserId()
    {
        await using var context = CreateContext(nameof(FarmerEdit_DoesNotReassignUserId));
        context.Farmers.Add(new Farmer
        {
            FarmerId = 3,
            Name = "Original Name",
            FarmName = "Original Farm",
            Email = "original@farm.test",
            Address = "1 Example Road",
            PhoneNumber = "+27 82 000 0000",
            UserId = "original-user"
        });
        await context.SaveChangesAsync();

        var userManager = MockUserManager();
        var audit = new Mock<IAuditService>();
        audit.Setup(a => a.LogActionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
            .Returns(Task.CompletedTask);
        var controller = new FarmerController(context, userManager.Object, audit.Object, new MemoryCache(new MemoryCacheOptions()));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = Principal("staff-user", "Employee") }
        };

        var posted = new Farmer
        {
            FarmerId = 3,
            Name = "Updated Name",
            FarmName = "Updated Farm",
            Email = "original@farm.test",
            Address = "1 Example Road",
            PhoneNumber = "+27 82 000 0000",
            UserId = "intruder-user"
        };

        var result = await controller.Edit(3, posted);

        Assert.IsType<RedirectToActionResult>(result);
        var stored = await context.Farmers.SingleAsync(f => f.FarmerId == 3);
        Assert.Equal("Updated Name", stored.Name);
        Assert.Equal("original-user", stored.UserId);
    }

    private static ApplicationDbContext CreateContext(string name)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .Options;
        return new ApplicationDbContext(options);
    }

    private static ProductController CreateProductController(ApplicationDbContext context, string userId, string role)
    {
        var userManager = MockUserManager();
        userManager.Setup(um => um.GetUserAsync(It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync(new ApplicationUser { Id = userId, UserName = userId, Email = userId + "@example.test" });
        var audit = new Mock<IAuditService>();
        audit.Setup(a => a.LogActionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
            .Returns(Task.CompletedTask);
        var controller = new ProductController(
            context,
            userManager.Object,
            new ProductNotifier(),
            audit.Object,
            new MemoryCache(new MemoryCacheOptions()));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = Principal(userId, role) }
        };
        return controller;
    }

    private static ClaimsPrincipal Principal(string userId, string role)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Name, userId),
            new Claim(ClaimTypes.Role, role)
        }, "mock"));
    }

    private static Mock<UserManager<ApplicationUser>> MockUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }
}

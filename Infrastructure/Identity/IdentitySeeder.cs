
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using Microsoft.AspNetCore.Identity;


namespace MicroERP.Infrastructure.Identity;

public static class IdentitySeeder
{
    // Roles are seeded in every environment (authorization depends on them).
    // The default administrator account is seeded only when
    // seedDefaultAdmin is true (Development). Production must provision its
    // own administrator explicitly; a hardcoded bootstrap password must
    // never be created there.
    public static async Task SeedAsync(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        bool seedDefaultAdmin = true)
    {
        string[] roles =
        {
            "SuperAdmin",
            "Admin",
            "Manager",
            "HR",
            "Accountant",
            "StoreKeeper",
            "Sales",
            "Administration",
            "Employee"
        };

        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new ApplicationRole
                {
                    Name = role,
                    IsSystem = true
                });
            }
        }
        if (!seedDefaultAdmin)
        {
            return;
        }

        //==============================
        const string email = "admin@microerp.com";

        var admin =
     await userManager.FindByEmailAsync(email);

        if (admin == null)
        {
            admin = new ApplicationUser
            {
                FullName = "System Administrator",
                Email = email,
                UserName = email,
                EmailConfirmed = true
            };

            await userManager.CreateAsync(
                admin,
                "Admin@123");
            var roleResult = await userManager.AddToRoleAsync(admin, SystemRoles.SuperAdmin);

        }

        if (!await userManager.IsInRoleAsync(
                admin,
                "SuperAdmin"))
        {
            await userManager.AddToRoleAsync(
                admin,
                "SuperAdmin");
        }
    }
    
}
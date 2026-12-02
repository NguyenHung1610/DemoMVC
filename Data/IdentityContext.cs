using DemoMVC.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Data;

public sealed class IdentityContext : IdentityDbContext<ApplicationUser>
{
    public IdentityContext(DbContextOptions<IdentityContext> options)
        : base(options)
    {
    }

    public DbSet<RoleActionPermission> RoleActionPermissions => Set<RoleActionPermission>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<RoleActionPermission>(entity =>
        {
            entity.HasKey(permission => new { permission.RoleId, permission.ActionKey });
            entity.Property(permission => permission.ActionKey).HasMaxLength(256);
            entity.Property(permission => permission.ControllerName).HasMaxLength(128);
            entity.Property(permission => permission.ActionName).HasMaxLength(128);
            entity.HasOne<Microsoft.AspNetCore.Identity.IdentityRole>()
                .WithMany()
                .HasForeignKey(permission => permission.RoleId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

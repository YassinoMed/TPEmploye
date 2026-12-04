using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Api.Data;

/// <summary>
/// Entity Framework Core database context for EmployeeManagement SQLite persistence.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserToken> UserTokens => Set<UserToken>();
    public DbSet<RevokedAccessToken> RevokedAccessTokens => Set<RevokedAccessToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyVersionIncrement();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyVersionIncrement();
        return base.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Increments the optimistic concurrency token of every modified aggregate so
    /// stale clients are rejected with HTTP 409 instead of silently overwriting data.
    /// </summary>
    private void ApplyVersionIncrement()
    {
        foreach (var entry in ChangeTracker.Entries<Employee>()
                     .Where(e => e.State == EntityState.Modified))
        {
            entry.Entity.Version += 1;
        }

        foreach (var entry in ChangeTracker.Entries<Department>()
                     .Where(e => e.State == EntityState.Modified))
        {
            entry.Entity.Version += 1;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Department>(entity =>
        {
            entity.HasKey(d => d.DepartmentId);
            entity.Property(d => d.DepartmentName)
                .IsRequired()
                .HasMaxLength(100)
                .UseCollation("NOCASE");
            entity.HasIndex(d => d.DepartmentName)
                .IsUnique();
            entity.Property(d => d.Version)
                .IsConcurrencyToken();
        });

        modelBuilder.Entity<Employee>(entity =>
        {
            entity.HasKey(e => e.EmployeeId);
            entity.Property(e => e.FirstName)
                .IsRequired()
                .HasMaxLength(100);
            entity.Property(e => e.LastName)
                .IsRequired()
                .HasMaxLength(100);
            entity.Property(e => e.Email)
                .IsRequired()
                .HasMaxLength(150)
                .UseCollation("NOCASE");
            entity.Property(e => e.PhotoPath)
                .HasMaxLength(255);
            entity.Property(e => e.PhotoThumbnailPath)
                .HasMaxLength(255);
            entity.Property(e => e.Version)
                .IsConcurrencyToken();

            // Only active records must have a unique email: a deleted record can be
            // replaced by a new employee and the trash entry keeps its own address.
            entity.HasIndex(e => e.Email)
                .IsUnique()
                .HasFilter("IsDeleted = 0");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.UpdatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(e => e.Department)
                .WithMany()
                .HasForeignKey(e => e.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Department>(entity =>
        {
            entity.Property(d => d.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(d => d.UpdatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Username)
                .IsRequired()
                .HasMaxLength(50)
                .UseCollation("NOCASE");
            entity.Property(u => u.Email)
                .HasMaxLength(254)
                .UseCollation("NOCASE");
            entity.Property(u => u.PasswordHash)
                .IsRequired()
                .HasMaxLength(100);
            entity.Property(u => u.Role)
                .IsRequired()
                .HasMaxLength(20);
            entity.Property(u => u.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.HasIndex(u => u.Username)
                .IsUnique();
            entity.HasIndex(u => u.Email)
                .IsUnique();
        });

        modelBuilder.Entity<UserToken>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Type)
                .IsRequired()
                .HasMaxLength(32);
            entity.Property(t => t.TokenHash)
                .IsRequired()
                .HasMaxLength(64);
            entity.Property(t => t.FamilyId)
                .IsRequired()
                .HasMaxLength(64);
            entity.Property(t => t.CreatedByIp)
                .HasMaxLength(64);
            entity.HasIndex(t => t.TokenHash)
                .IsUnique();
            entity.HasIndex(t => new { t.UserId, t.Type });
            entity.HasIndex(t => t.ExpiresAt);
            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RevokedAccessToken>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Jti)
                .IsRequired()
                .HasMaxLength(64);
            entity.HasIndex(t => new { t.UserId, t.Jti })
                .IsUnique();
            entity.HasIndex(t => t.ExpiresAt);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.EntityType)
                .IsRequired()
                .HasMaxLength(50);
            entity.Property(a => a.Action)
                .IsRequired()
                .HasMaxLength(20);
            entity.Property(a => a.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(a => a.CreatedBy)
                .HasMaxLength(100);
            entity.HasIndex(a => new { a.EntityType, a.EntityId });
            entity.HasIndex(a => a.CreatedAt);
        });
    }
}


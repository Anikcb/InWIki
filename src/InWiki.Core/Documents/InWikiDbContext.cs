using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Core.Documents;

public sealed class InWikiDbContext(DbContextOptions<InWikiDbContext> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var document = modelBuilder.Entity<Document>();
        document.Property(d => d.FileName).HasMaxLength(260);
        document.Property(d => d.StoredFileName).HasMaxLength(300);
        document.Property(d => d.ContentType).HasMaxLength(100);
        document.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
        document.HasIndex(d => d.UploadedAt);

        var user = modelBuilder.Entity<User>();
        user.Property(u => u.Name).HasMaxLength(100);
        user.Property(u => u.Email).HasMaxLength(256);
        user.Property(u => u.JobTitle).HasMaxLength(100);
        user.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        user.HasIndex(u => u.Email).IsUnique();
    }
}

using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Core.Documents;

public sealed class InWikiDbContext(DbContextOptions<InWikiDbContext> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserToken> UserTokens => Set<UserToken>();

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
        user.Property(u => u.SecurityStamp).HasMaxLength(64);
        user.Ignore(u => u.HasPassword);
        user.HasIndex(u => u.Email).IsUnique();

        var token = modelBuilder.Entity<UserToken>();
        token.Property(t => t.TokenHash).HasMaxLength(64);
        token.Property(t => t.Purpose).HasConversion<string>().HasMaxLength(20);
        token.HasIndex(t => t.TokenHash).IsUnique();
        // Removing a user removes their open links too.
        token.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

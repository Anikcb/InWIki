using Microsoft.EntityFrameworkCore;

namespace InWiki.Core.Documents;

public sealed class InWikiDbContext(DbContextOptions<InWikiDbContext> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var document = modelBuilder.Entity<Document>();
        document.Property(d => d.FileName).HasMaxLength(260);
        document.Property(d => d.StoredFileName).HasMaxLength(300);
        document.Property(d => d.ContentType).HasMaxLength(100);
        document.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
        document.HasIndex(d => d.UploadedAt);
    }
}

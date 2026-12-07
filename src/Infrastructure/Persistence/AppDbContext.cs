using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

/// <summary>
/// Одиниця роботи EF Core: відстежує завантажені рядки й на SaveChanges перетворює зміни на SQL.
/// Не потокобезпечний, тому в Api реєструється Scoped — окремий екземпляр на кожен HTTP-запит.
/// Схему описує Fluent API нижче; з неї згенеровано міграції в Migrations/.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<ProductRow> Products => Set<ProductRow>();
    public DbSet<BatchRow> Batches => Set<BatchRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var product = modelBuilder.Entity<ProductRow>();
        product.ToTable("Products");
        product.HasKey(p => p.Id);                                   // string-ключ (id з домену)
        product.Property(p => p.Id).HasMaxLength(32);
        product.Property(p => p.Sku).IsRequired().HasMaxLength(50);  // межі — як у валідаторі Api
        product.Property(p => p.Name).IsRequired().HasMaxLength(200);
        product.Property(p => p.Unit).IsRequired().HasMaxLength(20);
        product.Property(p => p.Quantity).IsRequired();
        product.Property(p => p.Price).IsRequired();
        product.Property(p => p.Note).HasMaxLength(500);
        product.Property(p => p.Status).IsRequired().HasMaxLength(20)
            .HasConversion<string>();                                // у файлі БД видно "Active", а не 0
        product.HasIndex(p => p.Sku).IsUnique();                     // артикул унікальний на рівні бази

        // 1:N: один товар — багато партій. Видалення товару видаляє і його журнал (ON DELETE CASCADE).
        product.HasMany(p => p.Batches)
            .WithOne(b => b.Product)
            .HasForeignKey(b => b.ProductId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BatchRow>(batch =>
        {
            batch.ToTable("Batches");
            batch.HasKey(b => b.Id);                                 // int → AUTOINCREMENT у SQLite
            batch.Property(b => b.ProductId).HasMaxLength(32);
            batch.Property(b => b.Amount).IsRequired();
            batch.Property(b => b.ReceivedAt).IsRequired();
            batch.ToTable(t => t.HasCheckConstraint("CK_Batches_Amount_Positive", "\"Amount\" > 0"));
        });
    }
}

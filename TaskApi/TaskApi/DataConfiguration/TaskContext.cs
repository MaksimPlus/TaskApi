using Microsoft.EntityFrameworkCore;
using TaskApi.Models;

namespace TaskApi.DataConfiguration;

public class TaskContext(DbContextOptions<TaskContext> options) : DbContext(options)
{
    public DbSet<TaskItem> Tasks { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TaskItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title)
                .IsRequired()
                .HasMaxLength(200);
            entity.Property(e => e.Priority)
                .HasDefaultValue(Priority.Medium);
            entity.Property(e => e.IsCompleted)
                .HasDefaultValue(false);
            entity.Property(e => e.RowVersion)
                .IsRowVersion();
        });
    }
}

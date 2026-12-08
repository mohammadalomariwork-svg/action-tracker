using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>Planning periods (WO-2026-12 F-4). Soft delete (query filter in AppDbContext).</summary>
public class PlanningPeriodConfiguration : IEntityTypeConfiguration<PlanningPeriod>
{
    public const int NameMaxLength = 100;

    public void Configure(EntityTypeBuilder<PlanningPeriod> builder)
    {
        builder.ToTable("PlanningPeriods");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(p => p.Name).IsRequired().HasMaxLength(NameMaxLength);
        builder.Property(p => p.Kind).HasConversion<int>().IsRequired();
        // No database default on IsActive: with a default of true EF would send nothing for an
        // inactive period (false is the CLR sentinel) and the row would read active.
        builder.Property(p => p.IsDeleted).HasDefaultValue(false);
        builder.Property(p => p.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(p => p.CreatedBy).HasMaxLength(450);
        builder.Property(p => p.UpdatedBy).HasMaxLength(450);

        // The lists ask for the periods overlapping a window.
        builder.HasIndex(p => new { p.StartDate, p.EndDate });
        builder.HasIndex(p => p.WorkCalendarId);

        builder.HasOne(p => p.WorkCalendar)
            .WithMany()
            .HasForeignKey(p => p.WorkCalendarId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

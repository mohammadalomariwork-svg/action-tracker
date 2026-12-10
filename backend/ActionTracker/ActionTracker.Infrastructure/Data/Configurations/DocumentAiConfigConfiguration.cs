using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>WO-2026-14 MM-1: one row of AI document parsing settings (migration <c>Add_DocumentAiConfig</c>).</summary>
public class DocumentAiConfigConfiguration : IEntityTypeConfiguration<DocumentAiConfig>
{
    public void Configure(EntityTypeBuilder<DocumentAiConfig> builder)
    {
        builder.ToTable("DocumentAiConfigs", t =>
        {
            // One row only: its id is fixed.
            t.HasCheckConstraint("CK_DocumentAiConfigs_SingleRow",
                $"[Id] = '{DocumentAiConfig.SingletonId:D}'");
            t.HasCheckConstraint("CK_DocumentAiConfigs_MaxWaitMinutes", "[MaxWaitMinutes] BETWEEN 5 AND 120");
            t.HasCheckConstraint("CK_DocumentAiConfigs_ImportsPerUserPerHour", "[ImportsPerUserPerHour] BETWEEN 1 AND 100");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnType("uniqueidentifier").ValueGeneratedNever();

        builder.Property(c => c.BaseUrl).IsRequired().HasMaxLength(500).HasDefaultValue(string.Empty);
        builder.Property(c => c.EncryptedApiKey).HasMaxLength(2000);
        builder.Property(c => c.IsEnabled).HasDefaultValue(false);
        builder.Property(c => c.MaxWaitMinutes).HasDefaultValue(30);
        builder.Property(c => c.ImportsPerUserPerHour).HasDefaultValue(10);

        builder.Property(c => c.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(c => c.CreatedBy).HasMaxLength(256);
        builder.Property(c => c.UpdatedBy).HasMaxLength(256);
    }
}

using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// The records created from an e-mail through the Outlook add-in (WO-2026-13 O-1). No query
/// filter: the Outlook add-in service returns a row only after loading the linked record through
/// that record's own filters. Polymorphic like <c>Documents</c> (no FK to the record); the creator
/// is a user (FK Restrict — users are never hard-deleted).
/// </summary>
public class EmailLinkConfiguration : IEntityTypeConfiguration<EmailLink>
{
    public const int InternetMessageIdMaxLength = 500;
    public const int ConversationIdMaxLength    = 500;
    public const int SubjectMaxLength           = 500;
    public const int SenderNameMaxLength        = 200;
    public const int SenderEmailMaxLength       = 320;
    public const int EntityTypeMaxLength        = 20;

    public void Configure(EntityTypeBuilder<EmailLink> builder)
    {
        builder.ToTable("EmailLinks", t =>
            t.HasCheckConstraint("CK_EmailLinks_EntityType", "[EntityType] IN (N'ActionItem', N'Project')"));

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(e => e.InternetMessageId).IsRequired().HasMaxLength(InternetMessageIdMaxLength);
        builder.Property(e => e.ConversationId).HasMaxLength(ConversationIdMaxLength);
        builder.Property(e => e.Subject).HasMaxLength(SubjectMaxLength);
        builder.Property(e => e.SenderName).HasMaxLength(SenderNameMaxLength);
        builder.Property(e => e.SenderEmail).HasMaxLength(SenderEmailMaxLength);
        // WO-2026-13 O-2 (AM-3): the e-mail's text, nvarchar(max), nullable; the 100,000-character
        // limit is applied by EmailConversionRules before the save.
        builder.Property(e => e.BodyText);
        builder.Property(e => e.EntityType).IsRequired().HasMaxLength(EntityTypeMaxLength);
        builder.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(e => e.CreatedAt).IsRequired().HasDefaultValueSql("GETUTCDATE()");

        // "Already in KUmmand Center" reads by message id; the record pages (O-6) by record.
        builder.HasIndex(e => e.InternetMessageId).HasDatabaseName("IX_EmailLinks_InternetMessageId");
        builder.HasIndex(e => new { e.EntityType, e.EntityId }).HasDatabaseName("IX_EmailLinks_EntityType_EntityId");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(e => e.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

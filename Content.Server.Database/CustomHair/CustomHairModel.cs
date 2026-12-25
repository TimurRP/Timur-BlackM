using System;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public sealed class CustomHairAsset
{
    public string Hash { get; set; } = null!;
    public byte[] Payload { get; set; } = null!;
}

public sealed class CustomHairStyle
{
    public Guid Id { get; set; }
    public int PreferenceId { get; set; }
    public Preference Preference { get; set; } = null!;
    public int LibrarySlot { get; set; }
    public string Name { get; set; } = null!;
    public string BaseMarking { get; set; } = null!;
    public string AssetHash { get; set; } = null!;
    public int Revision { get; set; }
}

public sealed class CustomHairAudit
{
    public Guid Id { get; set; }
    public DateTime TimeUtc { get; set; }
    public Guid? Actor { get; set; }
    public Guid Target { get; set; }
    public string Source { get; set; } = null!;
    public string Operation { get; set; } = null!;
    public string Reason { get; set; } = null!;
    public DateTime? UntilUtc { get; set; }
    public Guid? StyleId { get; set; }
    public int? Revision { get; set; }
}

internal static class CustomHairModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Preference>().Property(x => x.CustomHairGranted).HasDefaultValue(false);
        model.Entity<Preference>().Property(x => x.CustomHairBanReason).HasMaxLength(256);
        var audit = model.Entity<CustomHairAudit>();
        audit.ToTable("custom_hair_audit");
        audit.HasKey(x => x.Id);
        audit.Property(x => x.Id).ValueGeneratedNever();
        audit.Property(x => x.Source).HasMaxLength(32);
        audit.Property(x => x.Operation).HasMaxLength(16);
        audit.Property(x => x.Reason).HasMaxLength(256);
        audit.HasIndex(x => new { x.Target, x.TimeUtc });
        var assets = model.Entity<CustomHairAsset>();
        assets.ToTable("custom_hair_asset");
        assets.HasKey(x => x.Hash);
        assets.Property(x => x.Hash).HasMaxLength(64).ValueGeneratedNever();

        var styles = model.Entity<CustomHairStyle>();
        styles.ToTable("custom_hair_style", t => t.HasCheckConstraint("ck_custom_hair_library_slot", "library_slot >= 0 AND library_slot < 8"));
        styles.HasKey(x => x.Id);
        styles.Property(x => x.Id).ValueGeneratedNever();
        styles.Property(x => x.Name).HasMaxLength(32);
        styles.Property(x => x.BaseMarking).HasMaxLength(128);
        styles.Property(x => x.AssetHash).HasMaxLength(64);
        styles.Property(x => x.Revision).IsConcurrencyToken();
        styles.HasIndex(x => new { x.PreferenceId, x.LibrarySlot }).IsUnique();
        styles.HasOne(x => x.Preference).WithMany().HasForeignKey(x => x.PreferenceId).OnDelete(DeleteBehavior.Cascade);
        styles.HasOne<CustomHairAsset>().WithMany().HasForeignKey(x => x.AssetHash).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Profile>().HasOne(x => x.CustomHairStyle).WithMany().HasForeignKey(x => x.CustomHairStyleId).OnDelete(DeleteBehavior.SetNull);
    }
}

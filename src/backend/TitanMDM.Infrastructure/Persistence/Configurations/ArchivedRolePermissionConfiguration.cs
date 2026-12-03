using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using TitanMDM.Domain.Entities;

namespace TitanMDM.Infrastructure.Persistence.Configurations;

public sealed class ArchivedRolePermissionConfiguration
    : IEntityTypeConfiguration<ArchivedRolePermission>
{
    public void Configure(
        EntityTypeBuilder<ArchivedRolePermission> builder)
    {
        // Sin claves foráneas: es un registro histórico que debe
        // sobrevivir aunque el rol o el permiso cambien.
        builder.ToTable("ArchivedRolePermissions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PermissionCode)
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.ReplacedBy)
            .HasMaxLength(1000)
            .IsRequired();

        builder.HasIndex(x => new { x.RoleId, x.PermissionId })
            .IsUnique();
    }
}

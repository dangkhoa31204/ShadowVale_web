using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShadowVale.DAL.Entities;

namespace ShadowVale.DAL.Data.Configurations;

public class PlayerConfiguration : IEntityTypeConfiguration<Player>
{
    // Khai bao anh xa EF va rang buoc cho player an danh.
    public void Configure(EntityTypeBuilder<Player> builder)
    {
        builder.HasIndex(p => p.InstallId).IsUnique();
    }
}

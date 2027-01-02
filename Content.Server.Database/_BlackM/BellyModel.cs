using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

internal static class BellyModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Preference>().Property(x => x.BellyGranted).HasDefaultValue(false);
    }
}

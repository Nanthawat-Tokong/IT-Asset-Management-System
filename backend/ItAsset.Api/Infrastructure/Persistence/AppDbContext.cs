using Microsoft.EntityFrameworkCore;

namespace ItAsset.Api.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);

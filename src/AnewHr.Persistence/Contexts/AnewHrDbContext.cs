using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Contexts;

public sealed class AnewHrDbContext(DbContextOptions<AnewHrDbContext> options) : DbContext(options);

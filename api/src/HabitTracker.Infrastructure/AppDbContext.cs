using HabitTracker.Application;
using HabitTracker.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Infrastructure;

public sealed class AppUser : IdentityUser<Guid>;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IAppDbContext
{
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<Habit> Habits => Set<Habit>();
    public DbSet<HabitSchedule> HabitSchedules => Set<HabitSchedule>();
    public DbSet<HabitEntry> HabitEntries => Set<HabitEntry>();
    public DbSet<PlannedTask> Tasks => Set<PlannedTask>();
    public DbSet<FocusSession> FocusSessions => Set<FocusSession>();
    public DbSet<FocusSegment> FocusSegments => Set<FocusSegment>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<ScheduledNotification> ScheduledNotifications => Set<ScheduledNotification>();
    public DbSet<InAppNotification> InAppNotifications => Set<InAppNotification>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Enums as strings: readable in the database and the same on SQL Server and PostgreSQL.
        builder.Properties<HabitKind>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<ScheduleType>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<EntryStatus>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<EntrySource>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<TaskState>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<SessionState>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<NotificationType>().HaveConversion<string>().HaveMaxLength(30);
        builder.Properties<NotificationStatus>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<DayOfWeek>().HaveConversion<int>();
        builder.Properties<WeekDays>().HaveConversion<int>();

        // Every stored DateTime is UTC. SQL Server's datetime2 loses DateTimeKind, so mark it on read;
        // otherwise JSON would omit the "Z" and browsers would read the time as local.
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    /// <remarks>
    /// Links to Areas, Habits and Tasks use ClientSetNull (NO ACTION in the database): SQL Server rejects
    /// a second cascade path from AspNetUsers. The services clear those links before deleting.
    /// </remarks>
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<UserSettings>(e =>
        {
            e.HasKey(x => x.UserId);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.HasOne<AppUser>().WithOne().HasForeignKey<UserSettings>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Area>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Color).HasMaxLength(7);
            e.HasIndex(x => x.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Habit>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Goal).HasMaxLength(500);
            e.HasIndex(x => x.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Area>().WithMany().HasForeignKey(x => x.AreaId).OnDelete(DeleteBehavior.ClientSetNull);
            e.HasMany(x => x.Schedules).WithOne().HasForeignKey(x => x.HabitId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.HabitId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<HabitSchedule>(e => e.HasIndex(x => new { x.HabitId, x.EffectiveFrom }).IsUnique());

        b.Entity<HabitEntry>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(1000);
            e.HasIndex(x => new { x.HabitId, x.LocalDate }).IsUnique();
        });

        b.Entity<PlannedTask>(e =>
        {
            e.ToTable("Tasks");
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Note).HasMaxLength(2000);
            e.HasIndex(x => new { x.UserId, x.LocalDate });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Area>().WithMany().HasForeignKey(x => x.AreaId).OnDelete(DeleteBehavior.ClientSetNull);
        });

        b.Entity<FocusSession>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(2000);
            e.HasIndex(x => new { x.UserId, x.LocalDate });
            // Rule 5: at most one open (running or paused) session per user.
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("\"State\" <> 'Finished'").HasDatabaseName("IX_FocusSessions_OneOpenPerUser");
            e.ToTable(t => t.HasCheckConstraint("CK_FocusSessions_HabitOrTask", "\"HabitId\" IS NULL OR \"TaskId\" IS NULL"));
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Habit>().WithMany().HasForeignKey(x => x.HabitId).OnDelete(DeleteBehavior.ClientSetNull);
            e.HasOne<PlannedTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.ClientSetNull);
            e.HasOne<Area>().WithMany().HasForeignKey(x => x.AreaId).OnDelete(DeleteBehavior.ClientSetNull);
            e.HasMany(x => x.Segments).WithOne().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PushSubscription>(e =>
        {
            e.Property(x => x.Endpoint).HasMaxLength(1000);
            e.Property(x => x.P256dh).HasMaxLength(200);
            e.Property(x => x.Auth).HasMaxLength(100);
            e.Property(x => x.DeviceLabel).HasMaxLength(100);
            e.Property(x => x.UserAgent).HasMaxLength(500);
            e.HasIndex(x => x.Endpoint).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ScheduledNotification>(e =>
        {
            e.Property(x => x.DedupeKey).HasMaxLength(200);
            e.Property(x => x.Error).HasMaxLength(2000);
            e.HasIndex(x => x.DedupeKey).IsUnique();
            e.HasIndex(x => new { x.Status, x.DueAtUtc });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<InAppNotification>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(1000);
            e.Property(x => x.Url).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}


using Microsoft.Extensions.DependencyInjection;

namespace HabitTracker.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) => services
        .AddScoped<UserContext>()
        .AddScoped<AreaService>()
        .AddScoped<HabitService>()
        .AddScoped<TaskService>()
        .AddScoped<PlanService>()
        .AddScoped<SessionService>()
        .AddScoped<InsightsService>()
        .AddScoped<ExportService>()
        .AddScoped<NotificationEngine>()
        .AddScoped<PushService>()
        .AddScoped<SettingsService>();
}

namespace cyber_coordinator.API.Coordination;

public static class Registration
{
    // Use in the dedicated coordinator ASP.NET application, not globally in the hub.
    public static IServiceCollection AddCyberCoordinator<TBindings>(this IServiceCollection services)
        where TBindings : class, IBindings
    {
        services.AddScoped<IBindings, TBindings>();
        services.AddScoped<Coordinator>();
        services.AddControllers()
            .AddApplicationPart(typeof(ProjectsController).Assembly)
            .AddJsonOptions(options => Wire.Configure(options.JsonSerializerOptions));
        return services;
    }
}

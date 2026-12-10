using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Email;

namespace PermissionApp.Infrastructure.Email;

public static class EmailSetup
{
    /// <summary>
    /// SMTP when "Email:Smtp" has a host and a from address, otherwise a sender that says email
    /// isn't set up. Bad settings stop the app at startup rather than at the first email.
    /// </summary>
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SmtpOptions.SectionName);
        services.AddOptions<SmtpOptions>()
            .Bind(section)
            .Validate(o => !o.Problems().Any(), "Email settings")
            .ValidateOnStart();

        var options = section.Get<SmtpOptions>() ?? new SmtpOptions();
        var problems = options.Problems().ToList();
        if (problems.Count > 0)
        {
            throw new OptionsValidationException(SmtpOptions.SectionName, typeof(SmtpOptions), problems);
        }

        if (options.IsConfigured)
        {
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, NotConfiguredEmailSender>();
        }
        return services;
    }
}

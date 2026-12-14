using System.Text.RegularExpressions;
using DemoMVC.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace DemoMVC.Models.Process
{
    public class PolicyByPhoneNumberRequirement : IAuthorizationRequirement
    {
    }

    public class PolicyByPhoneNumberHandler : AuthorizationHandler<PolicyByPhoneNumberRequirement>
    {
        private static readonly Regex ValidPhoneRegex = new(@"^\+?[0-9]{9,15}$", RegexOptions.Compiled);
        private readonly IServiceProvider _serviceProvider;

        public PolicyByPhoneNumberHandler(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PolicyByPhoneNumberRequirement requirement)
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                return;
            }

            using var scope = _serviceProvider.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.GetUserAsync(context.User);
            if (user == null && !string.IsNullOrWhiteSpace(context.User.Identity?.Name))
            {
                user = await userManager.FindByNameAsync(context.User.Identity.Name);
            }

            if (user != null && IsValidPhoneNumber(user.PhoneNumber))
            {
                context.Succeed(requirement);
            }
        }

        public static bool IsValidPhoneNumber(string? phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber))
            {
                return false;
            }

            var normalized = phoneNumber
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .Replace(".", string.Empty);

            return ValidPhoneRegex.IsMatch(normalized);
        }
    }
}

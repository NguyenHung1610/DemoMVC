using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace DemoMVC.Models.ViewModels
{
    public class UserClaimVM
    {
        public string UserId { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập Claim Type.")]
        public string ClaimType { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập Claim Value.")]
        public string ClaimValue { get; set; } = string.Empty;

        public List<Claim> ExistingClaims { get; set; } = [];
    }
}

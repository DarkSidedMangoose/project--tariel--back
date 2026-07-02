using System.ComponentModel.DataAnnotations;

namespace ASP.MongoDb.API.Entities
{
    public class LoginRequest
    {
        [Required(ErrorMessage = "მომხმარებლის სახელი აუცილებელია")]
        [StringLength(20, MinimumLength = 3, ErrorMessage = "მომხმარებლის სახელი უნდა იყოს მინიმუმ 3 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^[a-zA-Z0-9_]+$", ErrorMessage = "მომხმარებლის სახელი უნდა შეიცავდეს მხოლოდ ასოებს, ციფრებს და _")]
        public string Username { get; set; }
        [Required(ErrorMessage = "პაროლი აუცილებელია")]
        [StringLength(20, MinimumLength = 8, ErrorMessage = "პაროლი უნდა იყოს მინიმუმ 8 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*[0-9])(?=.*[^a-zA-Z0-9]).+$",
    ErrorMessage = "პაროლი უნდა მოიცავდეს მინიმუმ 1 დიდ ასოს, 1 პატარა ასოს, 1 ციფრს და 1 სპეციალურ სიმბოლოს")]
        public string Password { get; set; }
    }
}

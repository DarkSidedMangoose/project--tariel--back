using System.ComponentModel.DataAnnotations;

namespace ASP.MongoDb.API.Entities
{
    public class AddTaskRequest
    {
        public FirstArgumentClass FirstArgument { get; set; }
        public AuthenticatedUserInfo SecondArgument { get; set; }
        public string thirdArgument { get; set; }
    }

    public class FirstArgumentClass { 
        public AddNew? addNew { get; set; }
    }

    public class AddNew {
        [Required(ErrorMessage = "საქმის ნომერი აუცილებელია")]
        [StringLength(20, MinimumLength = 4, ErrorMessage = "საქმის ნომერი უნდა იყოს მინიმუმ 4 და მაქსიმუმ 20 ციფრი")]
        [RegularExpression("^[0-9]+$", ErrorMessage = "საქმის ნომერი უნდა შეიცავდეს მხოლოდ ციფრებს")]
        public string workingCode { get; set; }

        [Required(ErrorMessage = "ბრალდებულის/მბრალდებელის სახელი აუცილებელია")]
        [StringLength(20, MinimumLength = 8, ErrorMessage = "სახელი უნდა იყოს მინიმუმ 8 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^[ა-ჰa-zA-Z\s]+$", ErrorMessage = "მხოლოდ ასოები და space ნებადართულია")]
        public string convicted { get; set; }

        [Required(ErrorMessage = "თარიღი აუცილებელია")]
        [RegularExpression(@"^\d{4}-\d{2}-\d{2}$", ErrorMessage = "თარიღი უნდა იყოს ფორმატში YYYY-MM-DD")]
        public string registerDate { get; set; }

        [Required(ErrorMessage = "მომხმარებლის სახელი აუცილებელია")]
        [StringLength(20, MinimumLength = 8, ErrorMessage = "მომხმარებლის სახელი უნდა იყოს მინიმუმ 8 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^[\u10A0-\u10FF\s]+$", ErrorMessage = "მხოლოდ ქართული ასოები და გამოტოვება დაშვებულია")]
        public string lawyer { get; set; }

        [Required(ErrorMessage = "რეგიონი აუცილებელია")]
        [StringLength(40, MinimumLength = 4, ErrorMessage = "რეგიონი უნდა იყოს მინიმუმ 4 და მაქსიმუმ 29 ასო")]
        [RegularExpression(@"^[\u10A0-\u10FF\s-]+$",ErrorMessage = "მხოლოდ ქართული ასოები, გამოტოვება და დეფისი დაშვებულია")]
        public string region { get; set; }
    
    }

    public class AuthenticatedUserInfo
    {
        public string? id { get; set; }
        public string? fullname { get; set; }
        public int? level { get; set; }
    }
}

using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using System.ComponentModel.DataAnnotations;

namespace ASP.MongoDb.API.Entities
{

    public class Users
    {
        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]

        public string? id { get; set; }

        [Required(ErrorMessage = "მომხმარებლის სახელი აუცილებელია")]
        [StringLength(20, MinimumLength = 8, ErrorMessage = "მომხმარებლის სახელი უნდა იყოს მინიმუმ 8 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^[\u10A0-\u10FF\s]+$", ErrorMessage = "მხოლოდ ქართული ასოები და გამოტოვება დაშვებულია")]
        public string? fullname { get; set; }

        
        [Required(ErrorMessage = "ID აუცილებელია")]
        [RegularExpression(@"^\d{11}$", ErrorMessage = "ID უნდა შეიცავდეს ზუსტად 11 ციფრს")]
        public string? userId { get; set; }
        [Required(ErrorMessage = "თარიღი აუცილებელია")]
        [DataType(DataType.Date, ErrorMessage = "თარიღი უნდა იყოს ფორმატში YYYY-MM-DD")]
        public string? dateOfBirth { get; set; }
        public string? rating { get; set; }
        public int? amountOfFinishedTasks { get; set; }
        public int? amountOfOnGoingTasks { get; set; }
        [Required(ErrorMessage = "ტელეფონის ნომერი აუცილებელია")]
        [RegularExpression(@"^5\d{8}$", ErrorMessage = "ტელეფონის ნომერი უნდა იწყებოდეს 5-ით და შეიცავდეს ზუსტად 9 ციფრს")]
        public string? phone { get; set; }
        [Required(ErrorMessage = "ელფოსტა აუცილებელია")]
        [EmailAddress(ErrorMessage = "გთხოვთ შეიყვანოთ სწორი ელფოსტა")]
        public string? email { get; set; }

        [Required(ErrorMessage = "მომხმარებლის სახელი აუცილებელია")]
        [StringLength(20, MinimumLength = 3, ErrorMessage = "მომხმარებლის სახელი უნდა იყოს მინიმუმ 3 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^[a-zA-Z0-9_]+$", ErrorMessage = "მომხმარებლის სახელი უნდა შეიცავდეს მხოლოდ ასოებს, ციფრებს და _")]
        public string? username { get; set; }
        
        [StringLength(20, MinimumLength = 8, ErrorMessage = "პაროლი უნდა იყოს მინიმუმ 8 და მაქსიმუმ 20 ასო")]
        [RegularExpression(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*[0-9])(?=.*[^a-zA-Z0-9]).+$",
    ErrorMessage = "პაროლი უნდა მოიცავდეს მინიმუმ 1 დიდ ასოს, 1 პატარა ასოს, 1 ციფრს და 1 სპეციალურ სიმბოლოს")]
        public string? passwordHash { get; set; }
        public string? role { get; set; }
        public string? position { get; set; }
        public int level { get; set; }
        public bool? isAdminBloked { get; set; }
        public string? imgUrl { get; set; }
        
        public Int32? winTasks { get; set; }
        public Int32? loseTasks { get; set; }

        [BsonIgnore]  
        // ✅ don’t serialize file
        public IFormFile? file { get; set; }
        public string? status { get; set; }
    }
    public class UpdateUserWhenRecoverTaskAsyncDto
    {
        public string id { get; set; }
        public bool isLoosed { get; set; }
        public string rating { get; set; }

        public int amountOfFinishedTasks { get; set; }
        public int amountOfOnGoingTasks { get; set; }
    }

}

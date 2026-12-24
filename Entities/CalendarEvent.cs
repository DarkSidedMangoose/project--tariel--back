using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using static ASP.MongoDb.API.Entities.templateChildValue;

namespace ASP.MongoDb.API.Entities
{
   
    
    public class CalendarEvent
    {
        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]
        public string? id { get; set; }

        [Required(ErrorMessage = "სათაური აუცილებელია")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "სათაური უნდა იყოს 3-100 სიმბოლო")]
        public string? title { get; set; }

        public string? userWhoCreate { get; set; }

        [Required(ErrorMessage = "დრო აუცილებელია")]
        [RegularExpression(@"^\d{2}:\d{2}$", ErrorMessage = "დრო უნდა იყოს ფორმატში HH:MM")]
        public string? time { get; set; }

        [StringLength(100, ErrorMessage = "ადგილმდებარეობა ძალიან გრძელია")]
        public string? location { get; set; }

        [Required(ErrorMessage = "ფერი აუცილებელია")]
        [RegularExpression(@"^#[0-9A-Fa-f]{6}$", ErrorMessage = "ფერი უნდა იყოს HEX ფორმატში")]
        public string? color { get; set; }


        [Required(ErrorMessage = "თარიღი აუცილებელია")]
        public DateTime? date { get; set; }
        [Range(1, 31, ErrorMessage = "დღე უნდა იყოს 1-დან 31-მდე")]
        public int day { get; set; }

        [Range(0.5, 3, ErrorMessage = "ხანგრძლივობა უნდა იყოს 0.5-დან 3 საათამდე")]
        public double? duration { get; set; }
        [Range(0, 23.99, ErrorMessage = "დაწყების საათი უნდა იყოს 0-დან 23.99-მდე")]
        public double? startHour { get; set; }




    }
    public class TakeWeeksDay
    {
        public DateOnly week1 { get; set; }
        public DateOnly week2 { get; set; }
        public DateOnly week3 { get; set; }
        public DateOnly week4 { get; set; }
        public DateOnly week5 { get; set; }
        public DateOnly week6 { get; set; }
        public DateOnly week7 { get; set; }

    }

    


}

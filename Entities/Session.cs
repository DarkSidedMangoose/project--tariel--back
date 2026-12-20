using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ASP.MongoDb.API.Entities
{
    public class Session
    {

        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]
        public string id { get; set; }

        public string SessionId { get; set; } = null!;
        public string UserId { get; set; } = null!;
        public string UserName { get; set; } = null!;
        public string? ConnectionId { get; set; }

        public DateTime CreatedAt { get; set; }
        public string? CreateAtGeorigaTime { get; set; }

        public DateTime LastActivity { get; set; }
        public string? LastActivityGeorgiaTime { get; set; }

        public DateTime LastHeartbeat { get; set; }
        public string? LastHeartBeatGeorgianTime { get; set; }
        public string? browser { get; set; }
        public string? device { get; set; }
        public string? ipAddress { get; set; }

        public bool IsActive { get; set; }


    }

  

}

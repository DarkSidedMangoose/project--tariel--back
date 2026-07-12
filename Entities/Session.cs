using MongoDB.Bson.Serialization.Attributes;

namespace ASP.MongoDb.API.Entities
{
    public class Session
    {

        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]
        public string id { get; set; }

        public DateTime day { get; set; }
        public List<CurrentDaySession> CurrentDaySessions { get; set; }

        
    }

    public class CurrentDaySession
    {
        public string userId { get; set; }

        public List<CurrentDaySessionForUser> userSessions { get; set; }
       
    }

    public class CurrentDaySessionForUser {
        public string connectionId { get; set; }
        public DateTime Date { get; set; }
        public string whenConnected { get; set; }
        public string whenDisconnected { get; set; }
        public bool status { get; set; }

    }


}

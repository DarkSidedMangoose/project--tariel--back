using MongoDB.Bson.Serialization.Attributes;

namespace ASP.MongoDb.API.Models
{
    public class SentTaskRequest
    {
        

        public string taskId { get; set; }
        public string receiveUserId { get; set; }
        
        
    }
    public class OverTaskRequest
    {
        public string taskId { get; set; }
        public string? userId { get; set; }
        public string? authenticatedUserId { get; set; }

        public string? result { get; set; }
        //public string? comment { get; set; }
    }
    public class DeclineTaskRequest
    {
        public string taskId { get; set; }
        public string comment { get; set; }
    }
}

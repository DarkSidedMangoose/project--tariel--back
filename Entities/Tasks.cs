using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using System.ComponentModel.DataAnnotations;

namespace ASP.MongoDb.API.Entities
{

    public class UpdateUserWhenEndTaskAsyncDto
    {
        public string id { get; set; }
        public bool isLoosed { get; set; }
        public string rating { get; set; }

        public int amountOfFinishedTasks { get; set; }
        public int amountOfOnGoingTasks { get; set; }
    }

    public class EndTaskDto
    {
        public string taskId { get; set; }
        public bool isLoose { get; set; }
    }

    public class Tasks
    {



        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]

        public string? id { get; set; }

        
        
        public string? workingCode { get; set; }
       
        public string? convicted { get; set; }
        public DateTime? timeSpan { get; set; }

        
        public string? registerDate { get; set; }

       
        public string? lawyer { get; set; }

        public bool? status { get; set; }
        public string? statusIdentifier { get; set; }
        public List<TaskLogEntry>? dataLogs { get; set; } = new List<TaskLogEntry>();
        public string? lawyerId { get; set; }

        public string? region { get; set; }
   


        public List<TaskAttachedData>? taskAttachedData { get; set; }
   
    public class TaskLogEntry
    {
        public int level { get; set; }
        public string? timestamp { get; set; }
        public string? addedByName { get; set; }
        public string? addedById { get; set; }
        public string? description { get; set; }
        public string? receiverName { get; set; }
        public string? receiverId { get; set; }
        public string? comment { get; set; }
        public string? imgUrl { get; set; }

    }

    public class TaskAttachedData
    {
        public List<string>? attachedUsers { get; set; }
        public DateTime timeSpan { get; set; }
        public string? identifyType { get; set; }
        public string? iconColor { get; set; }
        public string date { get; set; }
        public string? size { get; set; }
        public string? type { get; set; }
        public string? url { get; set; }
        public string? name { get; set; }

    }
    }

    
        public class TaskListDto
        {
            public string? id { get; set; }
            public string? workingCode { get; set; }
            public string? convicted { get; set; }
            public string? registerDate { get; set; }
            public string? lawyer { get; set; }

            public List<Tasks.TaskLogEntry>? dataLogs { get; set; }

            public string? statusIdentifier { get; set; }
            public string? lawyerId { get; set; }
            public string? region { get; set; }
        
        }


        public class TaskFieldResult<T>
        {
            public bool Found { get; set; }

            public T? Data { get; set; }
        }

}




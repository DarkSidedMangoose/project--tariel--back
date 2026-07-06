using Google.Protobuf;
using Grpc.Core;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using System.Net;

namespace ASP.MongoDb.API.Entities
{
    public class ServerLogs
    {

        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]
        public string? id { get; set; }

        public DateTime? timeStamp { get; set; }

        public string action { get; set; }
        public string userId { get; set; }

        public string? caseId { get; set; }

        public string? message { get; set; }

        public string? ipAddress { get; set; }
        public string? status { get; set; }
        public string? ramState { get; set; }
        public string? cpuState { get; set; }

        
    

}
}

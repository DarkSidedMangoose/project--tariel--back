using MongoDB.Bson.Serialization.Attributes;

namespace ASP.MongoDb.API.Entities
{
    public class GeorgianMap
    {
        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]
        public string? id { get; set; }
        public Int32? amountOfOnFinishedAll { get; set; }
        public Int32? amountOfOnGoingAll { get; set; }
        public Int32?  amountOfFWonAll{ get; set; }
        public Int32? amountOfLoseAll { get; set; }
        public List<RegionsInfo>? datasOfRegions { get; set; }

    }

    public class RegionsInfo {
        public string? region { get; set; }
        public Int32? onGoingTasks { get; set; }
        public Int32? finishedTasks { get; set; }
        public Int32? win { get; set; }
        public Int32? lose { get; set; }
    }

    public class UpdateMapStatisticsOnRecoverAsyncDto { 
    
        public string region { get; set; }
        public bool isLoose { get; set; }
    }

    public class UpdateMapStatisticsOnEndTaskAsyncDto
    {
        public string region { get; set; }
        public bool isLoose { get; set; }

    }


}

namespace LocationsService.Models;

using Amazon.DynamoDBv2.DataModel;

[DynamoDBTable("Locations")]
public class Location
{
    [DynamoDBHashKey("Id")]
    public required string Id { get; set; }

    [DynamoDBProperty]
    public required string Address { get; set; }

    [DynamoDBProperty]
    public required string ApiResponse { get; set; }
    
    [DynamoDBProperty("ttl")]
    public long TimeToLive { get; set; }
}
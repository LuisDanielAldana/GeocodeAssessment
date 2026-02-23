using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using LocationsService.Models;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace LocationsService;

public class Function
{
    private const string JsonContentType = "application/json";

    private static APIGatewayProxyResponse CreateResponse(int statusCode, string body)
    {
        return new APIGatewayProxyResponse
        {
            StatusCode = statusCode,
            Body = body,
            Headers = new Dictionary<string, string>
            {
                { "Content-Type", JsonContentType }
            }
        };
    }

    private readonly HttpClient _httpClient = new();
    private readonly DynamoDBContext _context;

    public Function()
    {
        var client = new AmazonDynamoDBClient();
        _context = new DynamoDBContext(client);
    }

    public async Task<APIGatewayProxyResponse> FunctionHandler(
        APIGatewayProxyRequest request,
        ILambdaContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Body))
        {
            return CreateResponse(400, JsonSerializer.Serialize(new { error = "Body is required" }));
        }

        var geocodeRequest = JsonSerializer.Deserialize<GeocodeRequest>(request.Body);

        if (geocodeRequest == null || string.IsNullOrWhiteSpace(geocodeRequest.Address))
        {
            return CreateResponse(400, JsonSerializer.Serialize(new { error = "Address is required" }));
        }

        var cacheKey = geocodeRequest.Address.ToLower();

        var existing = await _context.LoadAsync<Location>(cacheKey);

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        if (existing != null && existing.TimeToLive > now)
        {
            return CreateResponse(
                200,
                JsonSerializer.Serialize(new
                {
                    message = "from cache",
                    data = JsonSerializer.Deserialize<object>(existing.ApiResponse)
                })
            );
        }
        var apiKey = Environment.GetEnvironmentVariable("GOOGLE_API_KEY");

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return CreateResponse(500, JsonSerializer.Serialize(new { error = "Missing API key" }));
        }
        
        try
        {
            var url =
                $"https://maps.googleapis.com/maps/api/geocode/json?" +
                $"address={Uri.EscapeDataString(geocodeRequest.Address)}&key={apiKey}";

            var response = await _httpClient.GetStringAsync(url);

            var record = new Location
            {
                Id = cacheKey,
                Address = geocodeRequest.Address,
                ApiResponse = response,
                TimeToLive = DateTimeOffset.UtcNow
                    .AddDays(30)
                    .ToUnixTimeSeconds()
            };

            await _context.SaveAsync(record);
            
            return CreateResponse(201, response);
        }
        catch (Exception e)
        {
            context.Logger.LogLine($"Failed: {e}");
            return CreateResponse(500, JsonSerializer.Serialize(new { error = "Error calling external API" }));
        }
    }
}
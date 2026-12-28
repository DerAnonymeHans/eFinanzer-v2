using System.Net.Mime;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace eFinanzer.Common.Endpoints;

/// <summary>
/// multipart/form-data request with JSON in the field <c>data</c>, which refers to the files by their field names
/// </summary>
public record JsonForm<T> : IEndpointParameterMetadataProvider where T : class
{
    private const string DataField = "data";

    public required T Data { get; init; }

    public IFormFileCollection Files { get; init; } = new FormFileCollection();

    public static async ValueTask<JsonForm<T>?> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        if (!context.Request.HasFormContentType)
            throw new BadHttpRequestException("The request must be sent as multipart/form-data",
                StatusCodes.Status415UnsupportedMediaType);

        try
        {
            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            var options = context.RequestServices
                .GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
            var data = form.TryGetValue(DataField, out var json) ? JsonSerializer.Deserialize<T>(json.ToString(), options) : null;
            if (data is null)
                throw new BadHttpRequestException($"The form field '{DataField}' is required");

            return new JsonForm<T> { Data = data, Files = form.Files };
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            throw new BadHttpRequestException("The form could not be read", exception);
        }
    }

    public static void PopulateMetadata(ParameterInfo parameter, EndpointBuilder builder)
        => builder.Metadata.Add(new AcceptsMetadata([MediaTypeNames.Multipart.FormData], typeof(JsonForm<T>)));
}

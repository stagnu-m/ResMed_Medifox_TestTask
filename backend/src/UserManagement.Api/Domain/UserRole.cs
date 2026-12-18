using System.Text.Json.Serialization;

namespace UserManagement.Api.Domain;

public sealed class StrictJsonStringEnumConverter()
    : JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false);

[JsonConverter(typeof(StrictJsonStringEnumConverter))]
public enum UserRole
{
    User = 0,
    Admin = 1
}

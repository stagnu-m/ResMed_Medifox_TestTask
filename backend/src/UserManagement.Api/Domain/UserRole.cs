using System.Text.Json.Serialization;

namespace UserManagement.Api.Domain;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UserRole
{
    User = 0,
    Admin = 1
}

using TuteClass.Domain.Enums;
using System.Text.Json.Serialization;

namespace TuteClass.API.Contracts.Subscriptions;

public sealed record CreateSubscriptionOrderRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ServicePlanCode>))] ServicePlanCode PlanCode, Guid RequestId);

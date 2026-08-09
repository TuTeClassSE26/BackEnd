using MediatR;
using TuteClass.Application.Features.Users.DTOs;

namespace TuteClass.Application.Features.Users.Queries.GetMyProfile;

public sealed record GetMyProfileQuery : IRequest<UserProfileDto>;

using AnewHr.Application.Common.Security;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SystemStatus.Queries.GetSystemStatus;

public sealed record GetSystemStatusQuery : IRequest<GetSystemStatusResponse>, IAnonymousRequest;

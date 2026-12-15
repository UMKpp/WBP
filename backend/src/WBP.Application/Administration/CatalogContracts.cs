using System.ComponentModel.DataAnnotations;
using WBP.Domain.Enums;

namespace WBP.Application.Administration;

public class PageQuery
{
    [Range(1, int.MaxValue / 100)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;

    [StringLength(100)]
    public string? Search { get; init; }
}

public sealed class FloorQuery : PageQuery
{
    public Guid? OfficeId { get; init; }
}

public sealed class ResourceQuery : PageQuery
{
    public Guid? OfficeId { get; init; }
    public Guid? FloorId { get; init; }

    [EnumDataType(typeof(ResourceType))]
    public ResourceType? Type { get; init; }

    [Range(1, int.MaxValue)]
    public int? MinimumCapacity { get; init; }

    public Guid? AmenityId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record PageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
public sealed record OfficeDetails(Guid Id, string Name, string Location);
public sealed record FloorDetails(Guid Id, Guid OfficeId, int FloorNumber);
public sealed record AmenityDetails(Guid Id, string Name);
public sealed record ResourceDetails(Guid Id, string Name, ResourceType Type, int Capacity,
    Guid FloorId, Guid OfficeId, bool IsActive, IReadOnlyList<AmenityDetails> Amenities);

public sealed record SaveOfficeRequest(
    [Required, StringLength(100)] string Name,
    [Required, StringLength(200)] string Location);

public sealed record SaveFloorRequest([Required] Guid? OfficeId, [Required] int? FloorNumber);

public sealed record SaveAmenityRequest([Required, StringLength(100)] string Name);

public sealed record SaveResourceRequest(
    [Required, StringLength(100)] string Name,
    [Required, EnumDataType(typeof(ResourceType))] ResourceType? Type,
    [Range(1, int.MaxValue)] int Capacity,
    [Required] Guid? FloorId,
    [Required] bool? IsActive,
    [Required] Guid[] AmenityIds);

public sealed record SetResourceStatusRequest([Required] bool? IsActive);

public interface ICatalogService
{
    Task<PageResult<OfficeDetails>> ListOfficesAsync(PageQuery query, CancellationToken cancellationToken);
    Task<OfficeDetails> GetOfficeAsync(Guid officeId, CancellationToken cancellationToken);
    Task<OfficeDetails> SaveOfficeAsync(Guid? officeId, SaveOfficeRequest request, CancellationToken cancellationToken);
    Task DeleteOfficeAsync(Guid officeId, CancellationToken cancellationToken);

    Task<PageResult<FloorDetails>> ListFloorsAsync(FloorQuery query, CancellationToken cancellationToken);
    Task<FloorDetails> GetFloorAsync(Guid floorId, CancellationToken cancellationToken);
    Task<FloorDetails> SaveFloorAsync(Guid? floorId, SaveFloorRequest request, CancellationToken cancellationToken);
    Task DeleteFloorAsync(Guid floorId, CancellationToken cancellationToken);

    Task<PageResult<AmenityDetails>> ListAmenitiesAsync(PageQuery query, CancellationToken cancellationToken);
    Task<AmenityDetails> GetAmenityAsync(Guid amenityId, CancellationToken cancellationToken);
    Task<AmenityDetails> SaveAmenityAsync(Guid? amenityId, SaveAmenityRequest request, CancellationToken cancellationToken);

    Task<PageResult<ResourceDetails>> ListResourcesAsync(ResourceQuery query, bool canViewInactive, CancellationToken cancellationToken);
    Task<ResourceDetails> GetResourceAsync(Guid resourceId, bool canViewInactive, CancellationToken cancellationToken);
    Task<ResourceDetails> SaveResourceAsync(Guid? resourceId, SaveResourceRequest request, CancellationToken cancellationToken);
    Task SetResourceStatusAsync(Guid resourceId, SetResourceStatusRequest request, CancellationToken cancellationToken);
    Task DeleteResourceAsync(Guid resourceId, CancellationToken cancellationToken);
    Task DeleteAmenityAsync(Guid amenityId, CancellationToken cancellationToken);
}

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using WBP.Application.Administration;
using WBP.Domain.Entities;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Administration;

public sealed class CatalogService(ApplicationDbContext database) : ICatalogService
{
    private static readonly Expression<Func<Resource, ResourceDetails>> ResourceDetailsProjection = resource =>
        new ResourceDetails(resource.Id, resource.Name, resource.Type, resource.Capacity,
            resource.FloorId, resource.Floor.OfficeId, resource.IsActive,
            resource.ResourceAmenities.OrderBy(link => link.Amenity.Name).ThenBy(link => link.AmenityId)
                .Select(link => new AmenityDetails(link.AmenityId, link.Amenity.Name)).ToList());

    public Task<PageResult<OfficeDetails>> ListOfficesAsync(PageQuery query, CancellationToken cancellationToken)
    {
        var offices = database.Offices.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            offices = offices.Where(office => office.Name.ToUpper().Contains(search) ||
                office.Location.ToUpper().Contains(search));
        }

        return DatabasePage.ReadAsync(offices.OrderBy(office => office.Name).ThenBy(office => office.Id)
            .Select(office => new OfficeDetails(office.Id, office.Name, office.Location)), query, cancellationToken);
    }

    public async Task<OfficeDetails> GetOfficeAsync(Guid officeId, CancellationToken cancellationToken) =>
        await database.Offices.Where(office => office.Id == officeId)
            .Select(office => new OfficeDetails(office.Id, office.Name, office.Location))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new AdministrationException(AdministrationError.NotFound, "Office not found.");

    public async Task<OfficeDetails> SaveOfficeAsync(Guid? officeId, SaveOfficeRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var office = officeId is null ? new Office { Name = "", Location = "" }
            : await database.Offices.FindAsync([officeId.Value], cancellationToken)
                ?? throw new AdministrationException(AdministrationError.NotFound, "Office not found.");

        var name = request.Name.Trim();
        if (await database.Offices.AnyAsync(existing => existing.Id != office.Id &&
            EF.Functions.Collate(existing.Name, "NOCASE") == name, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "An office with this name already exists.");
        }

        office.Name = name;
        office.Location = request.Location.Trim();
        if (officeId is null)
        {
            database.Offices.Add(office);
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new OfficeDetails(office.Id, office.Name, office.Location);
    }

    public async Task DeleteOfficeAsync(Guid officeId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var office = await database.Offices.FindAsync([officeId], cancellationToken)
            ?? throw new AdministrationException(AdministrationError.NotFound, "Office not found.");
        if (await database.Floors.AnyAsync(floor => floor.OfficeId == officeId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "An office with floors cannot be deleted.");
        }

        database.Offices.Remove(office);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task<PageResult<FloorDetails>> ListFloorsAsync(FloorQuery query, CancellationToken cancellationToken)
    {
        var floors = database.Floors.AsNoTracking();
        if (query.OfficeId is Guid officeId)
        {
            floors = floors.Where(floor => floor.OfficeId == officeId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            floors = floors.Where(floor => floor.Office.Name.ToUpper().Contains(search));
        }

        return DatabasePage.ReadAsync(floors.OrderBy(floor => floor.Office.Name)
            .ThenBy(floor => floor.FloorNumber).ThenBy(floor => floor.Id)
            .Select(floor => new FloorDetails(floor.Id, floor.OfficeId, floor.FloorNumber)), query, cancellationToken);
    }

    public async Task<FloorDetails> GetFloorAsync(Guid floorId, CancellationToken cancellationToken) =>
        await database.Floors.Where(floor => floor.Id == floorId)
            .Select(floor => new FloorDetails(floor.Id, floor.OfficeId, floor.FloorNumber))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new AdministrationException(AdministrationError.NotFound, "Floor not found.");

    public async Task<FloorDetails> SaveFloorAsync(Guid? floorId, SaveFloorRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var floor = floorId is null ? new Floor()
            : await database.Floors.FindAsync([floorId.Value], cancellationToken)
                ?? throw new AdministrationException(AdministrationError.NotFound, "Floor not found.");

        var officeId = request.OfficeId!.Value;
        var floorNumber = request.FloorNumber!.Value;
        if (!await database.Offices.AnyAsync(office => office.Id == officeId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.InvalidRequest, "The selected office does not exist.");
        }

        if (await database.Floors.AnyAsync(existing => existing.Id != floor.Id &&
            existing.OfficeId == officeId && existing.FloorNumber == floorNumber, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "This floor number is already used in the office.");
        }

        floor.OfficeId = officeId;
        floor.FloorNumber = floorNumber;
        if (floorId is null)
        {
            database.Floors.Add(floor);
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new FloorDetails(floor.Id, floor.OfficeId, floor.FloorNumber);
    }

    public async Task DeleteFloorAsync(Guid floorId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var floor = await database.Floors.FindAsync([floorId], cancellationToken)
            ?? throw new AdministrationException(AdministrationError.NotFound, "Floor not found.");
        if (await database.Resources.AnyAsync(resource => resource.FloorId == floorId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "A floor with resources cannot be deleted.");
        }

        database.Floors.Remove(floor);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task<PageResult<AmenityDetails>> ListAmenitiesAsync(PageQuery query, CancellationToken cancellationToken)
    {
        var amenities = database.Amenities.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            amenities = amenities.Where(amenity => amenity.Name.ToUpper().Contains(search));
        }

        return DatabasePage.ReadAsync(amenities.OrderBy(amenity => amenity.Name).ThenBy(amenity => amenity.Id)
            .Select(amenity => new AmenityDetails(amenity.Id, amenity.Name)), query, cancellationToken);
    }

    public async Task<AmenityDetails> GetAmenityAsync(Guid amenityId, CancellationToken cancellationToken) =>
        await database.Amenities.Where(amenity => amenity.Id == amenityId)
            .Select(amenity => new AmenityDetails(amenity.Id, amenity.Name)).SingleOrDefaultAsync(cancellationToken)
        ?? throw new AdministrationException(AdministrationError.NotFound, "Amenity not found.");

    public async Task<AmenityDetails> SaveAmenityAsync(Guid? amenityId, SaveAmenityRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var amenity = amenityId is null ? new Amenity { Name = "" }
            : await database.Amenities.FindAsync([amenityId.Value], cancellationToken)
                ?? throw new AdministrationException(AdministrationError.NotFound, "Amenity not found.");

        var name = request.Name.Trim();
        if (await database.Amenities.AnyAsync(existing => existing.Id != amenity.Id &&
            EF.Functions.Collate(existing.Name, "NOCASE") == name, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "An amenity with this name already exists.");
        }

        amenity.Name = name;
        if (amenityId is null)
        {
            database.Amenities.Add(amenity);
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AmenityDetails(amenity.Id, amenity.Name);
    }

    public Task<PageResult<ResourceDetails>> ListResourcesAsync(ResourceQuery query, bool canViewInactive,
        CancellationToken cancellationToken)
    {
        var resources = database.Resources.AsNoTracking();
        if (!canViewInactive)
        {
            resources = resources.Where(resource => resource.IsActive);
        }

        if (query.IsActive is bool isActive)
        {
            resources = resources.Where(resource => resource.IsActive == isActive);
        }

        if (query.OfficeId is Guid officeId)
        {
            resources = resources.Where(resource => resource.Floor.OfficeId == officeId);
        }

        if (query.FloorId is Guid floorId)
        {
            resources = resources.Where(resource => resource.FloorId == floorId);
        }

        if (query.Type is { } type)
        {
            resources = resources.Where(resource => resource.Type == type);
        }

        if (query.MinimumCapacity is int minimumCapacity)
        {
            resources = resources.Where(resource => resource.Capacity >= minimumCapacity);
        }

        if (query.AmenityId is Guid amenityId)
        {
            resources = resources.Where(resource => resource.ResourceAmenities.Any(link => link.AmenityId == amenityId));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            resources = resources.Where(resource => resource.Name.ToUpper().Contains(search));
        }

        return DatabasePage.ReadAsync(resources.OrderBy(resource => resource.Name).ThenBy(resource => resource.Id)
            .Select(ResourceDetailsProjection), query, cancellationToken);
    }

    public async Task<ResourceDetails> GetResourceAsync(Guid resourceId, bool canViewInactive,
        CancellationToken cancellationToken) =>
        await database.Resources.AsNoTracking()
            .Where(resource => resource.Id == resourceId && (canViewInactive || resource.IsActive))
            .Select(ResourceDetailsProjection).SingleOrDefaultAsync(cancellationToken)
        ?? throw new AdministrationException(AdministrationError.NotFound, "Resource not found.");

    public async Task<ResourceDetails> SaveResourceAsync(Guid? resourceId, SaveResourceRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var resource = resourceId is null ? new Resource { Name = "" }
            : await database.Resources.Include(existing => existing.ResourceAmenities)
                .SingleOrDefaultAsync(existing => existing.Id == resourceId, cancellationToken)
                ?? throw new AdministrationException(AdministrationError.NotFound, "Resource not found.");

        var floorId = request.FloorId!.Value;
        if (!await database.Floors.AnyAsync(floor => floor.Id == floorId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.InvalidRequest, "The selected floor does not exist.");
        }

        var name = request.Name.Trim();
        if (await database.Resources.AnyAsync(existing => existing.Id != resource.Id && existing.FloorId == floorId &&
            EF.Functions.Collate(existing.Name, "NOCASE") == name, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict, "A resource with this name already exists on the floor.");
        }

        var amenityIds = request.AmenityIds.ToHashSet();
        if (amenityIds.Count != request.AmenityIds.Length)
        {
            throw new AdministrationException(AdministrationError.InvalidRequest, "An amenity may only be assigned once.");
        }

        var existingAmenities = await database.Amenities.CountAsync(amenity => amenityIds.Contains(amenity.Id), cancellationToken);
        if (existingAmenities != amenityIds.Count)
        {
            throw new AdministrationException(AdministrationError.InvalidRequest, "One or more selected amenities do not exist.");
        }

        resource.Name = name;
        resource.FloorId = floorId;
        resource.Type = request.Type!.Value;
        resource.Capacity = request.Capacity;
        resource.IsActive = request.IsActive!.Value;

        var assignedAmenityIds = resource.ResourceAmenities.Select(link => link.AmenityId).ToHashSet();
        database.ResourceAmenities.RemoveRange(resource.ResourceAmenities.Where(link => !amenityIds.Contains(link.AmenityId)).ToList());
        foreach (var amenityId in amenityIds)
        {
            if (!assignedAmenityIds.Contains(amenityId))
            {
                resource.ResourceAmenities.Add(new ResourceAmenity { AmenityId = amenityId });
            }
        }

        if (resourceId is null)
        {
            database.Resources.Add(resource);
        }

        await database.SaveChangesAsync(cancellationToken);
        var details = await GetResourceAsync(resource.Id, canViewInactive: true, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return details;
    }

    public async Task SetResourceStatusAsync(Guid resourceId, SetResourceStatusRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await database.Resources.Where(resource => resource.Id == resourceId)
            .ExecuteUpdateAsync(update => update.SetProperty(resource => resource.IsActive, request.IsActive!.Value),
                cancellationToken);
        if (updated == 0)
        {
            throw new AdministrationException(AdministrationError.NotFound, "Resource not found.");
        }
    }

    public async Task DeleteResourceAsync(Guid resourceId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var resource = await database.Resources.FindAsync([resourceId], cancellationToken)
            ?? throw new AdministrationException(AdministrationError.NotFound, "Resource not found.");

        if (await database.Bookings.AnyAsync(booking => booking.ResourceId == resourceId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict,
                "This resource has booking records. Deactivate it to preserve its booking history.");
        }

        database.Resources.Remove(resource);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteAmenityAsync(Guid amenityId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var amenity = await database.Amenities.FindAsync([amenityId], cancellationToken)
            ?? throw new AdministrationException(AdministrationError.NotFound, "Amenity not found.");

        if (await database.ResourceAmenities.AnyAsync(link => link.AmenityId == amenityId, cancellationToken))
        {
            throw new AdministrationException(AdministrationError.Conflict,
                "Remove this amenity from all resources before deleting it.");
        }

        database.Amenities.Remove(amenity);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

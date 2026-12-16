using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WBP.Infrastructure.Persistence.Migrations
{
    public partial class RefreshDemoResourceCatalog : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO Floors (Id, OfficeId, FloorNumber)
                SELECT 'A6F6C663-546F-445C-9D36-E883A720AC06', Id, 2
                FROM Offices
                WHERE Id = '640BEA14-4FFD-409A-8499-000000000002'
                  AND NOT EXISTS (SELECT 1 FROM Floors WHERE OfficeId = Offices.Id AND FloorNumber = 2);

                INSERT INTO Resources (Id, FloorId, Name, Type, Capacity, IsActive)
                SELECT '7494ED94-300D-4AC7-B5ED-6AC26E5FA881', Floors.Id, 'Satellite', 1, 8, 1
                FROM Floors
                WHERE Floors.Id = '640BEA14-4FFD-409A-8499-000000000003'
                  AND EXISTS (
                      SELECT 1 FROM Resources
                      WHERE Id = '640BEA14-4FFD-409A-8499-000000000006' AND Name = 'Lotus' AND Type = 1
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM Resources
                      WHERE Id = '7494ED94-300D-4AC7-B5ED-6AC26E5FA881'
                         OR (FloorId = Floors.Id AND Name = 'Satellite')
                  );

                INSERT OR IGNORE INTO ResourceAmenities (ResourceId, AmenityId)
                SELECT '7494ED94-300D-4AC7-B5ED-6AC26E5FA881', Id FROM Amenities
                WHERE changes() = 1 AND Id IN (
                    '640BEA14-4FFD-409A-8499-000000000012', '640BEA14-4FFD-409A-8499-000000000013'
                );

                INSERT OR IGNORE INTO ResourceAmenities (ResourceId, AmenityId)
                SELECT Resources.Id, Amenities.Id FROM Resources CROSS JOIN Amenities
                WHERE Resources.Type = 1
                  AND (Resources.Id, Resources.Name) IN (
                      ('640BEA14-4FFD-409A-8499-000000000006', 'Lotus'),
                      ('640BEA14-4FFD-409A-8499-000000000007', 'Orchid'),
                      ('640BEA14-4FFD-409A-8499-000000000008', 'Jasmine')
                  )
                  AND Amenities.Id IN (
                      '640BEA14-4FFD-409A-8499-000000000012', '640BEA14-4FFD-409A-8499-000000000013'
                  );

                WITH CurrentRooms (ResourceId, OldName, NewName, OfficeId, FloorNumber) AS (
                    VALUES ('640BEA14-4FFD-409A-8499-000000000006', 'Lotus', 'Pluto', '640BEA14-4FFD-409A-8499-000000000002', 2),
                           ('640BEA14-4FFD-409A-8499-000000000007', 'Orchid', 'Satern', '640BEA14-4FFD-409A-8499-000000000002', 1),
                           ('640BEA14-4FFD-409A-8499-000000000008', 'Jasmine', 'Jupiter', '640BEA14-4FFD-409A-8499-000000000001', 1)
                )
                UPDATE Resources
                SET Name = CurrentRooms.NewName, FloorId = Floors.Id
                FROM CurrentRooms JOIN Floors
                  ON Floors.OfficeId = CurrentRooms.OfficeId AND Floors.FloorNumber = CurrentRooms.FloorNumber
                WHERE Resources.Id = CurrentRooms.ResourceId AND Resources.Name = CurrentRooms.OldName AND Resources.Type = 1
                  AND NOT EXISTS (
                      SELECT 1 FROM Resources AS ExistingRoom
                      WHERE ExistingRoom.FloorId = Floors.Id AND ExistingRoom.Name = CurrentRooms.NewName
                  );

                WITH CurrentDesks (ResourceId, OldName, NewName) AS (
                    VALUES ('640BEA14-4FFD-409A-8499-000000000009', 'Hot Desk 1', 'COL1F01'),
                           ('640BEA14-4FFD-409A-8499-000000000010', 'Hot Desk 2', 'COL2F01'),
                           ('640BEA14-4FFD-409A-8499-000000000011', 'Hot Desk 3', 'KAN1F01')
                )
                UPDATE Resources
                SET Name = CurrentDesks.NewName
                FROM CurrentDesks
                WHERE Resources.Id = CurrentDesks.ResourceId AND Resources.Name = CurrentDesks.OldName AND Resources.Type = 2
                  AND NOT EXISTS (
                      SELECT 1 FROM Resources AS ExistingDesk
                      WHERE ExistingDesk.FloorId = Resources.FloorId AND ExistingDesk.Name = CurrentDesks.NewName
                  );
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Reverting the demo catalog could change resources with booking history. Restore a database backup if needed.");
    }
}

using ItAsset.Api.Modules.Assets;
using ItAsset.Api.Modules.Movements;

namespace ItAsset.Api.Tests.Movements;

public class MovementChecksTests
{
    private static readonly Guid Place = Guid.NewGuid();
    private static readonly Guid Department = Guid.NewGuid();

    private static Asset AssetWith(AssetStatus status, Guid? holder = null) => new()
    {
        Status = status,
        HolderUserId = holder,
        LocationId = Place,
        DepartmentId = Department,
    };

    [Fact]
    public void Assign_passes_a_spare_without_a_holder() =>
        MovementChecks.ForAssign(AssetWith(AssetStatus.Spare)).Should().BeNull();

    [Fact]
    public void Assign_refuses_an_asset_in_use() =>
        MovementChecks.ForAssign(AssetWith(AssetStatus.InUse, Guid.NewGuid())).Should().Be(MovementProblem.NotSpare);

    [Fact]
    public void Assign_refuses_a_spare_that_somehow_has_a_holder() =>
        MovementChecks.ForAssign(AssetWith(AssetStatus.Spare, Guid.NewGuid())).Should().Be(MovementProblem.HasHolder);

    [Fact]
    public void Every_check_refuses_a_disposed_asset_first()
    {
        var disposed = AssetWith(AssetStatus.Disposed);
        MovementChecks.ForAssign(disposed).Should().Be(MovementProblem.Disposed);
        MovementChecks.ForUnassign(disposed, onApprovedLoan: false).Should().Be(MovementProblem.Disposed);
        MovementChecks.ForPlaceTransfer(disposed, Guid.NewGuid(), null).Should().Be(MovementProblem.Disposed);
    }

    [Fact]
    public void Unassign_passes_an_asset_in_use_with_a_holder() =>
        MovementChecks.ForUnassign(AssetWith(AssetStatus.InUse, Guid.NewGuid()), onApprovedLoan: false).Should().BeNull();

    [Fact]
    public void Unassign_refuses_a_spare() =>
        MovementChecks.ForUnassign(AssetWith(AssetStatus.Spare), onApprovedLoan: false).Should().Be(MovementProblem.NoHolder);

    [Fact]
    public void Unassign_refuses_an_asset_on_an_approved_loan() =>
        MovementChecks.ForUnassign(AssetWith(AssetStatus.InUse, Guid.NewGuid()), onApprovedLoan: true).Should().Be(MovementProblem.OnLoan);

    [Fact]
    public void Transfer_refuses_an_asset_in_repair() =>
        MovementChecks.ForPlaceTransfer(AssetWith(AssetStatus.Repair), Guid.NewGuid(), null).Should().Be(MovementProblem.InRepair);

    [Fact]
    public void Transfer_to_the_same_place_and_department_changes_nothing() =>
        MovementChecks.ForPlaceTransfer(AssetWith(AssetStatus.Spare), Place, Department).Should().Be(MovementProblem.NothingChanged);

    [Fact]
    public void Transfer_to_a_new_place_only_passes() =>
        MovementChecks.ForPlaceTransfer(AssetWith(AssetStatus.InUse, Guid.NewGuid()), Guid.NewGuid(), Department).Should().BeNull();

    [Fact]
    public void Not_spare_reason_names_the_current_status_in_thai() =>
        MovementChecks.ToBulkReason(MovementProblem.NotSpare, AssetStatus.Repair)
            .Should().Be("มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: ซ่อม)");

    [Theory]
    [InlineData(MovementProblem.InRepair, "อยู่ระหว่างซ่อม โอนย้ายไม่ได้")]
    [InlineData(MovementProblem.NothingChanged, "สถานที่และหน่วยงานเป็นค่าเดิมอยู่แล้ว")]
    [InlineData(MovementProblem.HasHolder, "มีผู้ถืออยู่แล้ว")]
    [InlineData(MovementProblem.NoHolder, "ไม่ได้มอบหมายให้ใครถืออยู่")]
    [InlineData(MovementProblem.OnLoan, "อยู่ระหว่างการยืมตามคำขอยืม ให้รับคืนที่หน้ายืม-คืน")]
    [InlineData(MovementProblem.Disposed, "ทรัพย์สินถูกจำหน่ายแล้ว ไม่สามารถแก้ไขได้")]
    public void Bulk_reasons_are_the_agreed_thai_text(MovementProblem problem, string expected) =>
        MovementChecks.ToBulkReason(problem, AssetStatus.InUse).Should().Be(expected);
}

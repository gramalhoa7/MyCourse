using Microsoft.EntityFrameworkCore;

namespace MyCourseAPI.Tests.Tests;

// Compra, confirmação, cancelamento e acesso
[Collection(ApiCollection.Name)]
public class ContractsTests
{
    private readonly ApiFactory _api;
    public ContractsTests(ApiFactory api) => _api = api;

    private async Task<JsonElement> BuyAsync(TestUser student, int planId) =>
        await student.Client.PostAsJsonAsync("/Contracts", new { planId }).ExpectJson();

    // ---------- Comprar ----------

    [Fact]
    public async Task Buying_a_paid_plan_creates_a_pending_contract_without_access()
    {
        var planId = await _api.CreatePlanAsync(49.9m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();

        var contract = await BuyAsync(student, planId);

        Assert.Equal("Pending", contract.Str("status"));
        Assert.False(contract.Bool("isCurrent"));
        Assert.True(contract.IsNull("endDate"));
        Assert.Equal(49.9m, contract.GetProperty("pricePaid").GetDecimal());

        var access = await student.Client.GetAsync("/Contracts/Access").ExpectJson();
        Assert.False(access.Bool("hasAccess"));
    }

    [Fact]
    public async Task Buying_a_free_plan_activates_it_immediately()
    {
        var planId = await _api.CreatePlanAsync(0m, 3, Matters.Física);
        var student = await _api.NewStudentAsync();

        var contract = await BuyAsync(student, planId);

        Assert.Equal("Active", contract.Str("status"));
        Assert.True(contract.Bool("isCurrent"));
        Assert.False(contract.IsNull("endDate"));
    }

    [Fact]
    public async Task Buying_an_unknown_plan_returns_404()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Contracts", new { planId = 999999 }).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Buying_a_deleted_plan_returns_404()
    {
        var admin = await _api.AdminAsync();
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        await admin.DeleteAsync($"/Plans/{planId}").Expect(HttpStatusCode.OK);
        var student = await _api.NewStudentAsync();

        await student.Client.PostAsJsonAsync("/Contracts", new { planId }).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Buying_the_same_plan_twice_returns_409()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        await BuyAsync(student, planId);

        await student.Client.PostAsJsonAsync("/Contracts", new { planId }).Expect(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Buying_requires_login()
    {
        await _api.Anonymous().PostAsJsonAsync("/Contracts", new { planId = 1 }).Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Meus contratos e acesso ----------

    [Fact]
    public async Task Mine_lists_only_my_contracts()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var mine = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var contractId = (await BuyAsync(mine, planId)).GuidOf("id");

        var myList = await mine.Client.GetAsync("/Contracts/Mine").ExpectJson();
        var otherList = await other.Client.GetAsync("/Contracts/Mine").ExpectJson();

        Assert.True(myList.ContainsId(contractId));
        Assert.False(otherList.ContainsId(contractId));
    }

    [Fact]
    public async Task Mine_and_access_require_login()
    {
        await _api.Anonymous().GetAsync("/Contracts/Mine").Expect(HttpStatusCode.Unauthorized);
        await _api.Anonymous().GetAsync("/Contracts/Access").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Access_summary_for_staff_has_everything()
    {
        var staff = await _api.NewStaffAsync();

        var access = await staff.Client.GetAsync("/Contracts/Access").ExpectJson();

        Assert.True(access.Bool("hasAccess"));
        Assert.True(access.Bool("lifetime"));
        Assert.Equal(2, access.GetProperty("matters").Items().Count);
    }

    // ---------- Confirmar ----------

    [Fact]
    public async Task Staff_confirms_the_payment_and_the_student_gets_access()
    {
        var planId = await _api.CreatePlanAsync(49.9m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var staff = await _api.NewStaffAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        var confirmed = await staff.Client.PostEmptyAsync($"/Contracts/{contractId}/Confirm").ExpectJson();

        Assert.Equal("Active", confirmed.Str("status"));
        Assert.True(confirmed.Bool("isCurrent"));
        Assert.False(confirmed.IsNull("endDate"));   // plano mensal tem fim

        var access = await student.Client.GetAsync("/Contracts/Access").ExpectJson();
        Assert.True(access.Bool("hasAccess"));
        Assert.False(access.Bool("lifetime"));
        Assert.Equal(new[] { TestData.Mat }, access.GetProperty("matters").Strings());
    }

    [Fact]
    public async Task Confirming_makes_the_person_a_student_in_the_database()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var admin = await _api.AdminAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        await admin.PostEmptyAsync($"/Contracts/{contractId}/Confirm").Expect(HttpStatusCode.OK);

        var roles = await student.Client.GetAsync("/Profile/Roles").ExpectJson();
        Assert.Contains("Student", roles.GetProperty("inDatabase").Strings());
    }

    [Fact]
    public async Task Lifetime_plan_has_no_end_date()
    {
        var planId = await _api.CreatePlanAsync(500m, 4, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var admin = await _api.AdminAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        var confirmed = await admin.PostEmptyAsync($"/Contracts/{contractId}/Confirm").ExpectJson();

        Assert.True(confirmed.IsNull("endDate"));
        Assert.True(confirmed.Bool("isCurrent"));

        var access = await student.Client.GetAsync("/Contracts/Access").ExpectJson();
        Assert.True(access.Bool("lifetime"));
    }

    [Fact]
    public async Task Confirming_twice_returns_409()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var admin = await _api.AdminAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");
        await admin.PostEmptyAsync($"/Contracts/{contractId}/Confirm").Expect(HttpStatusCode.OK);

        await admin.PostEmptyAsync($"/Contracts/{contractId}/Confirm").Expect(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Confirming_unknown_contract_returns_404()
    {
        var admin = await _api.AdminAsync();

        await admin.PostEmptyAsync($"/Contracts/{Guid.NewGuid()}/Confirm").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Student_cannot_confirm_his_own_payment()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        await student.Client.PostEmptyAsync($"/Contracts/{contractId}/Confirm").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().PostEmptyAsync($"/Contracts/{contractId}/Confirm").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Expired_contract_gives_no_access()
    {
        var planId = await _api.CreatePlanAsync(0m, 3, Matters.Matemática);   // grátis: já nasce ativo
        var student = await _api.NewStudentAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        // Vence o contrato direto no banco (a API não tem rota para isso)
        await _api.WithDbAsync(async db =>
        {
            var contract = await db.Contracts.FirstAsync(c => c.Id == contractId);
            contract.EndDate = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        });

        var access = await student.Client.GetAsync("/Contracts/Access").ExpectJson();
        Assert.False(access.Bool("hasAccess"));
    }

    // ---------- Cancelar ----------

    [Fact]
    public async Task Student_cancels_his_pending_contract_and_can_buy_again()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        var cancelled = await student.Client.PostEmptyAsync($"/Contracts/{contractId}/Cancel").ExpectJson();
        Assert.Equal("Cancelled", cancelled.Str("status"));

        await student.Client.PostAsJsonAsync("/Contracts", new { planId }).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Student_cannot_cancel_an_active_contract()
    {
        var planId = await _api.CreatePlanAsync(0m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        await student.Client.PostEmptyAsync($"/Contracts/{contractId}/Cancel").Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Another_student_cannot_cancel_it_and_gets_404()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var owner = await _api.NewStudentAsync();
        var other = await _api.NewStudentAsync();
        var contractId = (await BuyAsync(owner, planId)).GuidOf("id");

        await other.Client.PostEmptyAsync($"/Contracts/{contractId}/Cancel").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Staff_can_cancel_an_active_contract_but_not_twice()
    {
        var planId = await _api.CreatePlanAsync(0m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var staff = await _api.NewStaffAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        var cancelled = await staff.Client.PostEmptyAsync($"/Contracts/{contractId}/Cancel").ExpectJson();
        Assert.Equal("Cancelled", cancelled.Str("status"));

        await staff.Client.PostEmptyAsync($"/Contracts/{contractId}/Cancel").Expect(HttpStatusCode.Conflict);

        var access = await student.Client.GetAsync("/Contracts/Access").ExpectJson();
        Assert.False(access.Bool("hasAccess"));
    }

    [Fact]
    public async Task Cancel_unknown_contract_returns_404_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.PostEmptyAsync($"/Contracts/{Guid.NewGuid()}/Cancel").Expect(HttpStatusCode.NotFound);
        await _api.Anonymous().PostEmptyAsync($"/Contracts/{Guid.NewGuid()}/Cancel").Expect(HttpStatusCode.Unauthorized);
    }

    // ---------- Lista da equipe ----------

    [Fact]
    public async Task Staff_lists_contracts_with_the_student_email_and_filters_by_status()
    {
        var planId = await _api.CreatePlanAsync(10m, 3, Matters.Matemática);
        var student = await _api.NewStudentAsync();
        var staff = await _api.NewStaffAsync();
        var contractId = (await BuyAsync(student, planId)).GuidOf("id");

        var pending = await staff.Client.GetAsync("/Contracts?status=Pending").ExpectJson();

        var item = pending.Items().First(x => x.GetProperty("contract").GuidOf("id") == contractId);
        Assert.Equal(student.Email, item.Str("userEmail"));
        Assert.All(pending.Items(), x => Assert.Equal("Pending", x.GetProperty("contract").Str("status")));

        var active = await staff.Client.GetAsync("/Contracts?status=Active").ExpectJson();
        Assert.DoesNotContain(active.Items(), x => x.GetProperty("contract").GuidOf("id") == contractId);
    }

    [Fact]
    public async Task Contracts_list_is_forbidden_for_students_and_needs_login()
    {
        var student = await _api.NewStudentAsync();

        await student.Client.GetAsync("/Contracts").Expect(HttpStatusCode.Forbidden);
        await _api.Anonymous().GetAsync("/Contracts").Expect(HttpStatusCode.Unauthorized);
    }
}

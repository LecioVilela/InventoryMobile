using System.Net.Http.Json;
using System.Text.Json;
using InventoryMobile.Services;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed class TeamPage : WorkspacePage
{
    private sealed record Member(Guid OwnerId, Guid UserId, string Username, string Organization, string Role, bool Accepted, Guid Version);
    private sealed record Profile(Guid UserId, string UserName);
    private readonly Entry _current = new() { IsPassword = true, Placeholder = "Current password", MaxLength = 128 };
    private readonly Entry _new = new() { IsPassword = true, Placeholder = "New password · 12–128 characters", MaxLength = 128 };

    public TeamPage(AuthenticatedApiClient client) : base(client, "Profile and team")
    {
        Tools.Add(ActionButton("My inventory", async () => { Client.SelectWorkspace(null); await Refresh(); }));
        Tools.Add(ActionButton("Invite a teammate", () => Invite(null)));
        Tools.Add(ActionButton("Refresh", Refresh));
        Tools.Add(ActionButton("Generate recovery code", () => Navigation.PushModalAsync(new PasswordPage(Client))));
        Tools.Add(ActionButton("Expiration alerts", async () =>
        {
            var answer = await DisplayActionSheetAsync("Days before expiry","Cancel",null,"7","15","30","60");
            if (int.TryParse(answer,out var days)) Preferences.Default.Set("expiry.window",days);
        }));
#if IOS || MACCATALYST
        Tools.Add(ActionButton("Toggle biometric lock on resume", () => DeviceAccess.Toggle(this)));
#endif
#if IOS
        Tools.Add(ActionButton("Daily reminder", () => DeviceAccess.Remind(this)));
#endif
        Tools.Add(_current);
        Tools.Add(_new);
        Tools.Add(ActionButton("Change password", async () =>
        {
            try { await Post("password",new { current = _current.Text, replacement = _new.Text }); }
            finally { _current.Text = _new.Text = ""; }
        }));
    }

    protected override void OnDisappearing()
    {
        _current.Text = _new.Text = "";
        base.OnDisappearing();
    }

    private async Task Invite(Member? existing)
    {
        var org = existing?.Organization ?? await Ask("Organization","Workspace name");
        var email = await Ask("Team","Registered email address");
        var role = await DisplayActionSheetAsync("Access","Cancel",null,"Viewer","Operator","Manager","Revoked");
        if (role is not (null or "Cancel") && await DisplayAlertAsync(org,$"Set access for {email} to {role}?","Confirm","Cancel"))
            await Post("team",new { email, organization = org, role, version = existing?.Version ?? Guid.Empty });
    }

    protected override async Task Refresh()
    {
        Rows.Clear();
        var me = await Read<Profile>("users/me");
        var members = await Read<Member[]>("operations/team");
        var active = members.FirstOrDefault(x => x.OwnerId == Client.Workspace && x.UserId == me.UserId && x.Accepted);
        Add(me.UserName + " · " + (active?.Organization ?? "Personal inventory"));
        foreach (var m in members)
        {
            var text = $"{m.Organization} · {m.Username}\n{m.Role} · {(m.Accepted ? "Active" : "Inactive")}";
            if (m.OwnerId == me.UserId)
                Add(text, ActionButton("Change access", () => Invite(m)));
            else if (m.Role != "Revoked")
                Add(text, ActionButton(m.Accepted ? "Switch workspace" : "Accept invitation", async () =>
                {
                    if (!m.Accepted) await Post($"team/{m.OwnerId}/accept",m.Version);
                    Client.SelectWorkspace(m.OwnerId);
                    await Refresh();
                }));
        }
    }
}

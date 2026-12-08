using System.Text.Json;
using BogoMaps.Models;
namespace BogoMaps.Services;

public sealed class ReportData
{
    public static ReportData Instance { get; } = new();
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private FirestoreReportClient? cloud;
    private readonly SemaphoreSlim mutationGate = new(1, 1);
    public string Notice { get; private set; } = "";
    /// <summary>true cuando el aviso requiere atención (sin conexión, copia local, error); false para avisos informativos.</summary>
    public bool NoticeIsWarning { get; private set; }
    private void Info(string text) { Notice = text; NoticeIsWarning = false; }
    private void Warn(string text) { Notice = text; NoticeIsWarning = true; }
    private async Task<FirestoreReportClient> CloudAsync()
    {
        if (cloud != null) return cloud;
        using var input = await FileSystem.OpenAppPackageFileAsync("firebase-client.json");
        using var data = await JsonDocument.ParseAsync(input);
        return cloud = new FirestoreReportClient(http, data.RootElement.GetProperty("ProjectId").GetString()!,
            data.RootElement.TryGetProperty("FirestoreDatabaseId", out var db) ? db.GetString()! : "(default)");
    }
    private static void SameAccount(string uid)
    {
        if (AuthenticationService.Instance.Current?.UserId != uid) throw new OperationCanceledException("La cuenta cambió durante la operación.");
    }
    private static void SameScope(string? uid)
    {
        if (AuthenticationService.Instance.Current?.UserId != uid) throw new OperationCanceledException("La cuenta cambió durante la operación.");
    }
    public async Task<List<PedestrianReport>> ReadAsync()
    {
        var uid = AuthenticationService.Instance.Current?.UserId;
        var local = await LocalRepository.Instance.ReadAsync();
        SameScope(uid);
        if (AuthenticationService.Instance.Current == null) return local;
        var shared = await LocalRepository.Instance.ReadCommunityCacheAsync();
        SameScope(uid);
        return local.Concat(shared).GroupBy(r => r.Id).Select(g => g.Last()).ToList();
    }
    private async Task CacheAsync(string uid, List<PedestrianReport> reports)
    {
        SameAccount(uid);
        var cached = await LocalRepository.Instance.ReadCommunityCacheAsync();
        SameAccount(uid);
        foreach (var report in reports)
            if (report.OwnerId == uid && cached.FirstOrDefault(r => r.Id == report.Id) is { } previous)
            {
                report.Photo ??= previous.Photo;
                if (report.Photos.Count == 0) report.Photos = previous.Photos;
            }
        await LocalRepository.Instance.CacheCommunityAsync(reports);
    }
    public async Task<ReportPage> FeedAsync(ReportCursor? after = null, bool mine = false, bool favorites = false)
    {
        var scope = AuthenticationService.Instance.Current?.UserId;
        var local = await LocalRepository.Instance.ReadAsync();
        SameScope(scope);
        if (scope == null)
        {
            // El invitado puede LEER la comunidad con una identidad anónima; sus guardados y reportes siguen siendo locales.
            if (!favorites && !mine)
            {
                try
                {
                    var guestId = await AuthenticationService.Instance.GuestIdentityAsync();
                    var page = await (await CloudAsync()).FeedAsync(guestId.UserId, guestId.Token, after);
                    SameScope(scope);
                    foreach (var report in page.Reports) { report.Saved = false; report.Confirmed = false; report.ConfirmedAt = null; }
                    Info("Modo invitado: ves los reportes de la comunidad. Inicia sesión para publicar, guardar o confirmar.");
                    if (after == null) page.Reports.InsertRange(0, local);
                    return page;
                }
                catch (Exception ex) when (ex is FirebaseAuthException or CommunityException or HttpRequestException or TaskCanceledException or InvalidDataException) { }
            }
            Info("Modo invitado: reportes locales. Inicia sesión para consultar y publicar en la comunidad.");
            return new(local.Where(r => !favorites || r.Saved).ToList(), null);
        }
        (string UserId, string Token) identity;
        try { identity = await AuthenticationService.Instance.IdentityAsync(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            SameScope(scope);
            Warn("Sin conexión para renovar la sesión. Se muestra la copia local disponible.");
            var cached = await ReadAsync();
            return new(cached.Where(r => (!mine || !r.IsShared || r.OwnerId == scope) && (!favorites || r.Saved)).ToList(), null);
        }
        if (identity.UserId != scope) throw new OperationCanceledException("La cuenta cambió durante la operación.");
        try
        {
            var client = await CloudAsync();
            var page = favorites ? await client.FavoritesAsync(identity.UserId, identity.Token, after) : await client.FeedAsync(identity.UserId, identity.Token, after, mine);
            SameAccount(identity.UserId);
            await CacheAsync(identity.UserId, page.Reports);
            Info("Comunidad actualizada. Los ejemplos y los reportes privados permanecen locales.");
            if (after == null) page.Reports.InsertRange(0, local.Where(r => !favorites || r.Saved));
            return page;
        }
        catch (Exception ex) when (ex is CommunityException or HttpRequestException or TaskCanceledException)
        {
            SameAccount(identity.UserId);
            Warn(ex is CommunityException ? ex.Message : "Sin conexión con la comunidad. Se muestra la copia local disponible; los cambios compartidos necesitan conexión.");
            var cached = await ReadAsync();
            return new(cached.Where(r => (!mine || !r.IsShared || r.OwnerId == identity.UserId) && (!favorites || r.Saved)).ToList(), null);
        }
    }
    public async Task<PedestrianReport?> GetAsync(string id)
    {
        var scope = AuthenticationService.Instance.Current?.UserId;
        var local = await LocalRepository.Instance.ReadAsync();
        SameScope(scope);
        var own = local.FirstOrDefault(r => r.Id == id);
        if (own != null) return own;
        if (scope == null)
        {
            // Invitado: lectura de un reporte comunitario con la identidad anónima.
            var guestId = await AuthenticationService.Instance.GuestIdentityAsync();
            var guestReport = await (await CloudAsync()).GetAsync(id, guestId.UserId, guestId.Token);
            SameScope(scope);
            guestReport.Saved = guestReport.Confirmed = false;
            guestReport.ConfirmedAt = null;
            Info("Inicia sesión para guardar, confirmar o reportar este punto.");
            return guestReport;
        }
        (string UserId, string Token) identity;
        try { identity = await AuthenticationService.Instance.IdentityAsync(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            SameScope(scope);
            var cached = (await LocalRepository.Instance.ReadCommunityCacheAsync()).FirstOrDefault(r => r.Id == id);
            SameScope(scope);
            if (cached == null) throw;
            Warn("Copia local: no fue posible renovar la sesión sin conexión.");
            return cached;
        }
        if (identity.UserId != scope) throw new OperationCanceledException("La cuenta cambió durante la operación.");
        try
        {
            var report = await (await CloudAsync()).GetAsync(id, identity.UserId, identity.Token);
            await CacheAsync(identity.UserId, [report]);
            Info("Reporte actualizado desde la comunidad.");
            return report;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException || ex is CommunityException { Code: not "NOT_FOUND" })
        {
            SameAccount(identity.UserId);
            var cached = (await LocalRepository.Instance.ReadCommunityCacheAsync()).FirstOrDefault(r => r.Id == id);
            if (cached == null) throw;
            Warn(ex is CommunityException ? ex.Message + " Se muestra una copia local." : "Copia local: no fue posible consultar el estado actual de la comunidad.");
            return cached;
        }
    }
    public async Task PublishAsync(PedestrianReport report)
    {
        var identity = await AuthenticationService.Instance.IdentityAsync();
        if (report.IsDemo) throw new ArgumentException("Los ejemplos no se publican.");
        var client = await CloudAsync();
        try { await client.PublishAsync(report, identity.UserId, identity.Token); }
        catch (CommunityException ex) when (ex.Code == "ALREADY_EXISTS")
        {
            var existing = await client.GetAsync(report.Id, identity.UserId, identity.Token);
            if (existing.OwnerId != identity.UserId || existing.Description != report.Description || existing.Address != report.Address ||
                existing.Latitude != report.Latitude || existing.Longitude != report.Longitude || existing.Category != report.Category || existing.Severity != report.Severity ||
                existing.Lighting != report.Lighting || existing.Pavement != report.Pavement || existing.Accessibility != report.Accessibility || existing.Noise != report.Noise ||
                existing.Flow != report.Flow || existing.Anonymous != report.Anonymous)
                throw new CommunityException("Este borrador ya se publicó con otros datos. Revísalo en Explorar antes de crear otro reporte.");
        }
        SameAccount(identity.UserId);
        Info("Reporte publicado en la comunidad.");
        try
        {
            var published = await client.GetAsync(report.Id, identity.UserId, identity.Token);
            published.Photo = report.Photo;
            published.Photos = report.Photos;
            await CacheAsync(identity.UserId, [published]);
        }
        catch (Exception ex) when (ex is CommunityException or IOException or HttpRequestException or TaskCanceledException or JsonException)
        { Warn("Reporte publicado. No fue posible actualizar la copia local; pulsa ↻ en el mapa cuando haya conexión."); }
    }
    public async Task<PedestrianReport> ChangeAsync(PedestrianReport report, string action)
    {
        if (action.StartsWith("flag:", StringComparison.Ordinal)) return await FlagAsync(report, action[5..]);
        await mutationGate.WaitAsync();
        try
        {
            var copy = JsonSerializer.Deserialize<PedestrianReport>(JsonSerializer.Serialize(report))!;
            if (!copy.IsShared)
            {
                var scope = AuthenticationService.Instance.Current?.UserId;
                copy = (await LocalRepository.Instance.ReadAsync()).FirstOrDefault(r => r.Id == report.Id) ?? throw new InvalidOperationException("El reporte no pertenece al almacenamiento de esta sesión.");
                SameScope(scope);
                if (action == "save") copy.Saved = !copy.Saved;
                else if (action == "confirm") { copy.Confirmed = true; copy.ConfirmedAt = DateTimeOffset.UtcNow; }
                else if (action == "resolve") copy.Resolved = !copy.Resolved;
                else throw new ArgumentException("Acción no válida.");
                await LocalRepository.Instance.SaveAsync(copy);
                Info("Cambio guardado en este dispositivo.");
                return copy;
            }
            var identity = await AuthenticationService.Instance.IdentityAsync();
            var client = await CloudAsync();
            if (action == "save") { await client.SetFavoriteAsync(copy.Id, identity.UserId, identity.Token, !copy.Saved); copy.Saved = !copy.Saved; }
            else if (action == "confirm") { await client.ConfirmAsync(copy.Id, identity.UserId, identity.Token); copy.Confirmed = true; copy.ConfirmedAt = DateTimeOffset.UtcNow; }
            else if (action == "resolve")
            {
                if (copy.OwnerId != identity.UserId) throw new InvalidOperationException("Solo el autor puede resolver o reabrir este reporte.");
                await client.ResolveAsync(copy.Id, identity.Token, !copy.Resolved); copy.Resolved = !copy.Resolved;
            }
            else throw new ArgumentException("Acción no válida.");
            SameAccount(identity.UserId);
            // A confirmed remote write remains successful if the local cache is unavailable.
            try { await CacheAsync(identity.UserId, [copy]); Info("Cambio guardado en la comunidad."); }
            catch (Exception ex) when (ex is IOException or JsonException) { Warn("Cambio guardado en la comunidad; la copia local no pudo actualizarse."); }
            return copy;
        }
        finally { mutationGate.Release(); }
    }
    private async Task<PedestrianReport> FlagAsync(PedestrianReport report, string reason)
    {
        if (!report.IsShared) throw new InvalidOperationException("Solo se pueden reportar publicaciones de la comunidad.");
        var identity = await AuthenticationService.Instance.IdentityAsync();
        if (report.OwnerId == identity.UserId) throw new InvalidOperationException("No puedes reportar tu propia publicación.");
        await (await CloudAsync()).FlagAsync(report.Id, identity.UserId, identity.Token, reason);
        SameAccount(identity.UserId);
        Info("El reporte quedó marcado para revisión de moderación.");
        return report;
    }
}

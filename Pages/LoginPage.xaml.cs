using BogoMaps.Services;
namespace BogoMaps.Pages;

public partial class LoginPage : ContentPage
{
    private bool busy;
    private bool restoreAttempted;
    private bool registerMode;
    private bool showErrors; // Los errores por campo se muestran después del primer intento de envío.
    public LoginPage()
    {
        InitializeComponent();
#if ANDROID || WINDOWS
        // "Continuar con Apple" solo tiene sentido en iOS/macOS; en Android Google ocupa todo el ancho.
        AppleButton.IsVisible = false;
        Grid.SetColumnSpan(GoogleButton, 2);
#endif
        ApplyMode();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (restoreAttempted) { RestoreOverlay.IsVisible = false; return; }
        restoreAttempted = true;
        try
        {
            await RunAsync("Restaurar sesión", async () =>
            {
                if (await AuthenticationService.Instance.RestoreAsync()) await ExploreAsync();
            });
        }
        finally { RestoreOverlay.IsVisible = false; }
    }

    private async void OnInvitadoTapped(object? sender, TappedEventArgs e) => await GuestAsync();
    private Task GuestAsync() => RunAsync("Acceso invitado", async () =>
    {
        await AuthenticationService.Instance.SignOutAsync();
        ClaveEntry.Text = "";
        await ExploreAsync();
    });
    private static Task ExploreAsync() => Shell.Current.GoToAsync("//explorar");
    private void OnUsuarioCompleted(object? sender, EventArgs e) => ClaveEntry.Focus();
    private void OnClaveCompleted(object? sender, EventArgs e)
    {
        if (registerMode) ConfirmEntry.Focus();
        else OnSubmitClicked(sender, e);
    }
    private void OnToggleClave(object? sender, EventArgs e)
    {
        ClaveEntry.IsPassword = !ClaveEntry.IsPassword;
        ConfirmEntry.IsPassword = ClaveEntry.IsPassword;
        SemanticProperties.SetDescription(MostrarClaveButton, ClaveEntry.IsPassword ? "Mostrar contraseña" : "Ocultar contraseña");
    }

    // ---- Modo Iniciar sesión / Crear cuenta ----
    private void OnModeLoginClicked(object? sender, EventArgs e) => SetMode(false);
    private void OnModeRegisterClicked(object? sender, EventArgs e) => SetMode(true);
    private void SetMode(bool register)
    {
        if (registerMode == register) return;
        registerMode = register;
        showErrors = false;
        ConfirmEntry.Text = "";
        ApplyMode();
    }
    private void ApplyMode()
    {
        FormTitle.Text = registerMode ? "Crea tu cuenta" : "Inicia sesión";
        IntroLabel.Text = registerMode
            ? "Crea tu cuenta para publicar reportes, guardar puntos y cuidar a la comunidad caminante de Bogotá."
            : "Inicia sesión para reportar el estado de las vías, guardar tus puntos favoritos y cuidar a la comunidad caminante de Bogotá.";
        SubmitButton.Text = registerMode ? "Crear cuenta →" : "Iniciar sesión →";
        RecoveryButton.IsVisible = !registerMode;
        PasswordRules.IsVisible = ConfirmSection.IsVisible = registerMode;
        ClaveEntry.ReturnType = registerMode ? ReturnType.Next : ReturnType.Go;
        foreach (var (button, selected) in new[] { (ModeLoginButton, !registerMode), (ModeRegisterButton, registerMode) })
        {
            button.BackgroundColor = Res(selected ? "SurfaceLowest" : "SurfaceContainer");
            button.TextColor = Res(selected ? "BrandPrimaryDark" : "OnSurfaceVariant");
        }
        Validate();
    }
    private static Color Res(string key) => (Color)Application.Current!.Resources[key];

    // ---- Validación por campo ----
    private void OnFieldChanged(object? sender, TextChangedEventArgs e) => Validate();
    /// <summary>Actualiza la lista de requisitos y, tras el primer intento, los errores bajo cada campo. Devuelve true si todo es válido.</summary>
    private bool Validate()
    {
        var checks = CredentialRules.Check(ClaveEntry.Text);
        SetRule(RuleLength, checks.Length, "Al menos 8 caracteres");
        SetRule(RuleUpper, checks.Upper, "Una letra mayúscula");
        SetRule(RuleLower, checks.Lower, "Una letra minúscula");
        SetRule(RuleDigit, checks.Digit, "Un número");
        SetRule(RuleSymbol, checks.Symbol, "Un símbolo (por ejemplo ! # - _)");
        var emailOk = ShowError(EmailField, EmailError, CredentialRules.EmailError(UsuarioEntry.Text));
        var passwordOk = ShowError(PasswordField, PasswordError, CredentialRules.PasswordError(ClaveEntry.Text, registerMode));
        var confirmOk = !registerMode || ShowError(ConfirmField, ConfirmError, CredentialRules.ConfirmError(ClaveEntry.Text, ConfirmEntry.Text));
        return emailOk && passwordOk && confirmOk;
    }
    private static void SetRule(Label label, bool met, string text)
    {
        label.Text = (met ? "✓ " : "○ ") + text;
        label.TextColor = Res(met ? "BrandSecondary" : "Outline");
    }
    private bool ShowError(Border field, Label label, string? error)
    {
        var visible = showErrors && error != null;
        label.Text = error ?? "";
        label.IsVisible = visible;
        field.StrokeThickness = visible ? 1.5 : 0;
        return error == null;
    }

    private async void OnSubmitClicked(object? sender, EventArgs e)
    {
        showErrors = true;
        if (!Validate()) return;
        var register = registerMode;
        await RunAsync(register ? "Crear cuenta" : "Iniciar sesión", async () =>
        {
            await AuthenticationService.Instance.SignInAsync(UsuarioEntry.Text ?? "", ClaveEntry.Text ?? "", register);
            ClaveEntry.Text = ConfirmEntry.Text = "";
            showErrors = false;
            await ExploreAsync();
        });
    }
    private async void OnGoogleClicked(object? sender, EventArgs e) => await RunAsync("Continuar con Google", async () =>
    {
        await AuthenticationService.Instance.GoogleAsync();
        ClaveEntry.Text = "";
        await ExploreAsync();
    });
    private async void OnRecoveryClicked(object? sender, EventArgs e)
    {
        // Para recuperar solo hace falta un correo válido; el error se muestra bajo el campo.
        if (CredentialRules.EmailError(UsuarioEntry.Text) is { } error)
        {
            EmailError.Text = error; EmailError.IsVisible = true; EmailField.StrokeThickness = 1.5;
            UsuarioEntry.Focus();
            return;
        }
        await RunAsync("Recuperar contraseña", async () =>
        {
        await AuthenticationService.Instance.ResetAsync(UsuarioEntry.Text ?? "");
        await DisplayAlert("Revisa tu correo", "Si existe una cuenta con ese correo, recibirás instrucciones para recuperar el acceso. Revisa también la carpeta de spam.", "OK");
        });
    }
    private async void OnAppleClicked(object? sender, EventArgs e) => await DisplayAlert("Continuar con Apple",
        "El acceso con Apple necesita su configuración independiente. Puedes usar Google, correo o el acceso invitado.", "OK");

    private async Task RunAsync(string title, Func<Task> action)
    {
        if (busy) return;
        busy = true;
        LoginForm.IsEnabled = false;
        AuthBusy.IsVisible = AuthBusy.IsRunning = true;
        try { await action(); }
        catch (OperationCanceledException) { /* Closing Google's chooser is not a failed login. */ }
        catch (Exception ex) when (ex is FirebaseAuthException or ArgumentException or PlatformNotSupportedException or InvalidOperationException)
        { await DisplayAlert(title, ex.Message, "OK"); }
        catch (Exception)
        { await DisplayAlert(title, "No se pudo completar la operación. Revisa tu conexión e inténtalo de nuevo.", "OK"); }
        finally { busy = false; LoginForm.IsEnabled = true; AuthBusy.IsVisible = AuthBusy.IsRunning = false; }
    }
}

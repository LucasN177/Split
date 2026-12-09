using Split.Core.Interfaces.Infrastructure;
using Split.Core.Interfaces.Response;
using Split.Core.Models;
using Split.Core.Models.Database;
using Supabase.Gotrue;
using Supabase.Gotrue.Exceptions;
using Task = System.Threading.Tasks.Task;

namespace Split.Infrastructure;

public class AuthRepository(Supabase.Client client, LocalStorageSessionPersistence persistence): IAuthRepository
{
    /// <summary>Session so lange vor Ablauf erneuern.</summary>
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    public const string SessionExpiredMessage = "Sitzung abgelaufen";

    public async Task<IResponse> Initialize()
    {
        try
        {
            // client.InitializeAsync() lädt die gespeicherte Session in Supabase 1.1.1 nicht
            // (man müsste sich nach jedem Neuladen neu anmelden) – daher selbst laden.
            client.Auth.LoadSession();
            return await EnsureFreshSession();
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse> EnsureFreshSession()
    {
        var session = client.Auth.CurrentSession;
        if (session is null || string.IsNullOrEmpty(session.AccessToken) || string.IsNullOrEmpty(session.RefreshToken))
            return Response.Success();
        if (session.ExpiresAt() > DateTime.UtcNow + RefreshMargin)
            return Response.Success();

        try
        {
            if (session.Expired())
            {
                // RefreshSession() verwirft abgelaufene Sessions lokal, ohne den Server zu fragen.
                // SetSession(…, true) erneuert über den Server mit dem (länger gültigen) Refresh-Token.
                await client.Auth.SetSession(session.AccessToken, session.RefreshToken, true);
            }
            else
            {
                await client.Auth.RefreshSession();
            }

            // Realtime mit dem neuen Token weiterbetreiben
            try
            {
                if (client.Auth.CurrentSession?.AccessToken is { } token)
                    client.Realtime.SetAuth(token);
            }
            catch (Exception)
            {
                // Realtime nicht verbunden
            }
            return Response.Success();
        }
        catch (GotrueException ex) when (ex.Reason is FailureHint.Reason.InvalidRefreshToken or FailureHint.Reason.ExpiredRefreshToken
                                             or FailureHint.Reason.UserBadLogin
                                         // Neuere Supabase-Fehlerformate ("refresh_token_not_found", "validation_failed")
                                         // kennt Gotrue 6.0.3 nicht (Reason = Unknown) – jede 4xx-Antwort heißt: Token ungültig
                                         || ex.StatusCode is >= 400 and < 500)
        {
            // Refresh-Token ungültig (z.B. abgemeldet auf einem anderen Gerät) → neu anmelden
            await Logout();
            return Response.Failure(SessionExpiredMessage, ex);
        }
        catch (Exception ex)
        {
            // Offline oder Server nicht erreichbar: Session behalten (zuletzt geladene Daten bleiben nutzbar)
            // und später erneut versuchen. SetSession hat sie beim Fehlschlag verworfen → wiederherstellen.
            if (client.Auth.CurrentSession is null)
            {
                persistence.SaveSession(session);
                client.Auth.LoadSession();
            }
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse<Session>> Login(string email, string password)
    {
        try
        {
            var result = await client.Auth.SignInWithPassword(email.Trim(), password);
            return result is not null ? Response<Session>.Success(result) : Response<Session>.Failure("Anmeldung fehlgeschlagen");
        }
        catch (GotrueException ex)
        {
            return Response<Session>.Failure(Translate(ex));
        }
        catch (Exception ex)
        {
            return Response<Session>.Failure(ex);
        }
    }

    public async Task<IResponse<Session?>> Register(string email, string password, UserDto metadata)
    {
        try
        {
            var options = new SignUpOptions
            {
                Data = new Dictionary<string, object>
                {
                    ["username"] = metadata.Username,
                    ["vorname"] = metadata.Vorname,
                    ["nachname"] = metadata.Nachname
                }
            };
            // Session ist null, wenn eine E-Mail-Bestätigung erforderlich ist
            var result = await client.Auth.SignUp(email.Trim(), password, options);
            return Response<Session?>.Success(result);
        }
        catch (GotrueException ex)
        {
            return Response<Session?>.Failure(Translate(ex));
        }
        catch (Exception ex)
        {
            return Response<Session?>.Failure(ex);
        }
    }

    public async Task<IResponse> Logout()
    {
        try
        {
            await client.Auth.SignOut();
            return Response.Success();
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse> ResetPassword(string email, string redirectTo)
    {
        try
        {
            await client.Auth.ResetPasswordForEmail(new ResetPasswordForEmailOptions(email.Trim()) { RedirectTo = redirectTo });
            return Response.Success();
        }
        catch (GotrueException ex)
        {
            return Response.Failure(Translate(ex), ex);
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse> UpdatePassword(string newPassword)
    {
        try
        {
            await client.Auth.Update(new UserAttributes { Password = newPassword });
            return Response.Success();
        }
        catch (GotrueException ex)
        {
            return Response.Failure(ex.Message.Contains("different", StringComparison.OrdinalIgnoreCase)
                ? "Das neue Passwort muss sich vom alten unterscheiden."
                : Translate(ex), ex);
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse<Session>> SessionFromUrl(Uri uri)
    {
        try
        {
            var session = await client.Auth.GetSessionFromUrl(uri, true);
            return session is not null ? Response<Session>.Success(session) : Response<Session>.Failure("Link ungültig");
        }
        catch (GotrueException ex)
        {
            return Response<Session>.Failure(Translate(ex));
        }
        catch (Exception ex)
        {
            return Response<Session>.Failure(ex);
        }
    }

    public Task<IResponse<Session>> GetCurrentSession()
    {
        try
        {
            return Task.FromResult(client.Auth.CurrentSession is not null ? Response<Session>.Success(client.Auth.CurrentSession) : Response<Session>.Failure("No login available"));
        }
        catch (Exception exception)
        {
            return Task.FromException<IResponse<Session>>(exception);
        }
    }

    public Task<IResponse<User>> GetCurrentUser()
    {
        try
        {
            return Task.FromResult(client.Auth.CurrentUser is not null ? Response<User>.Success(client.Auth.CurrentUser) : Response<User>.Failure("No login available"));
        }
        catch (Exception exception)
        {
            return Task.FromException<IResponse<User>>(exception);
        }
    }

    public async Task<IResponse> UpdateUserMetadata(UserDto user)
    {
        try
        {
            var userId = client.Auth.CurrentUser?.Id ?? throw new InvalidOperationException("Nicht angemeldet");
            var result = await client.From<UserDto>()
                .Where(x => x.UserId == userId)
                .Set(x => x.Username, user.Username)
                .Set(x => x.Vorname, user.Vorname)
                .Set(x => x.Nachname, user.Nachname)
                .Update(QueryHelpers.ReturnRepresentation);

            // Ohne Treffer (fehlende Zeile oder RLS) meldet die API trotzdem Erfolg
            return result.Models.Count > 0
                ? Response.Success()
                : Response.Failure("Profil konnte nicht gespeichert werden (kein Profil-Eintrag oder keine Berechtigung).", null);
        }
        catch (Exception ex) when (ex.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
        {
            return Response.Failure("Dieser Benutzername ist bereits vergeben.", ex);
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse<UserDto>> GetUserMetadata(string id)
    {
        try
        {
            var result = await client.From<UserDto>().Where(x => x.UserId == id).Get();
            var user = result.Models.FirstOrDefault();
            return user is not null ? Response<UserDto>.Success(user) : Response<UserDto>.Failure("No user found");
        }
        catch (Exception ex)
        {
            return Response<UserDto>.Failure(ex);
        }
    }

    private static string Translate(GotrueException ex) => ex.Reason switch
    {
        FailureHint.Reason.UserBadLogin or FailureHint.Reason.UserBadPassword or FailureHint.Reason.UserBadMultiple
            => "E-Mail oder Passwort ist falsch.",
        FailureHint.Reason.UserEmailNotConfirmed => "Bitte bestätige zuerst deine E-Mail-Adresse.",
        FailureHint.Reason.UserAlreadyRegistered => "Diese E-Mail-Adresse ist bereits registriert.",
        FailureHint.Reason.UserBadEmailAddress => "Die E-Mail-Adresse ist ungültig.",
        FailureHint.Reason.UserTooManyRequests => "Zu viele Versuche. Bitte warte einen Moment.",
        FailureHint.Reason.Offline => "Keine Verbindung zum Server.",
        _ => "Es ist ein Fehler aufgetreten. Bitte versuche es erneut."
    };
}

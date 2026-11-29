using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nakama;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NakamaFarsi.Sdk.Auth
{
    public sealed class LoginMethods
    {
        public Dictionary<string, bool> Methods { get; set; } = new Dictionary<string, bool>(StringComparer.Ordinal);
        public string GoogleWebClientId { get; set; }
        public string GoogleAndroidClientId { get; set; }
        public string GoogleIosClientId { get; set; }
        public bool UnverifiedLogin { get; set; }
        public bool PasswordReset { get; set; }
        public bool EmailVerify { get; set; }
        public int CodeLength { get; set; }
        public JObject Raw { get; set; }

        public bool IsEnabled(string method) => Methods.TryGetValue(method ?? string.Empty, out var on) && on;
    }

    public sealed class EmailCodeSent
    {
        public bool Sent { get; set; }
        public string Email { get; set; }
        public int ExpiresIn { get; set; }
        public int ResendAfter { get; set; }
        public int CodeLength { get; set; }
        public JObject Raw { get; set; }
    }

    public sealed class EmailStatus
    {
        public string Email { get; set; }
        public bool Verified { get; set; }
        public bool UnverifiedLogin { get; set; }
        public bool VerifyEnabled { get; set; }
        public JObject Raw { get; set; }
    }

    public sealed class PasswordResetResult
    {
        public bool Ok { get; set; }
        public bool LoggedOut { get; set; }
        public JObject Raw { get; set; }
    }

    public sealed class EmailLogin
    {
        public const string PathPrefix = "/v2/login";

        private readonly NakamaFarsiClient _client;

        public EmailLogin(NakamaFarsiClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public IHttpSend Http { get; set; } = new HttpClientSend();

        public async Task<ISession> LoginAsync(string email, string password, bool create = false, string username = null, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                throw new ApiException(ApiError.Invalid("email", "required"));
            }

            if (string.IsNullOrEmpty(password))
            {
                throw new ApiException(ApiError.Invalid("password", "required"));
            }

            var session = await _client.Session.AuthenticateEmailAsync(email.Trim(), password, username, create, ct).ConfigureAwait(false);
            _client.AfterLogin();
            return session;
        }

        public async Task<LoginMethods> LoginMethodsAsync(CancellationToken ct = default)
        {
            var raw = await Send("GET", "/methods", null, ct).ConfigureAwait(false);
            var methods = new LoginMethods { Raw = raw };
            if (raw["methods"] is JObject m)
            {
                foreach (var p in m.Properties())
                {
                    methods.Methods[p.Name] = p.Value.Type == JTokenType.Boolean && (bool)p.Value;
                }
            }

            methods.GoogleWebClientId = (string)raw.SelectToken("google.web") ?? string.Empty;
            methods.GoogleAndroidClientId = (string)raw.SelectToken("google.android") ?? string.Empty;
            methods.GoogleIosClientId = (string)raw.SelectToken("google.ios") ?? string.Empty;
            methods.UnverifiedLogin = (bool?)raw.SelectToken("email.unverifiedLogin") ?? true;
            methods.PasswordReset = (bool?)raw.SelectToken("email.reset") ?? false;
            methods.EmailVerify = (bool?)raw.SelectToken("email.verify") ?? false;
            methods.CodeLength = (int?)raw.SelectToken("email.codeLength") ?? 0;
            return methods;
        }

        public async Task<EmailCodeSent> RequestPasswordResetAsync(string email, CancellationToken ct = default)
        {
            Require("email", email);
            var raw = await Send("POST", "/password-reset/request", new JObject { ["email"] = email.Trim(), ["lang"] = _client.Language }, ct).ConfigureAwait(false);
            return Sent(raw, email.Trim());
        }

        public async Task<PasswordResetResult> ConfirmPasswordResetAsync(string email, string code, string newPassword, CancellationToken ct = default)
        {
            Require("email", email);
            Require("code", code);
            if (string.IsNullOrEmpty(newPassword))
            {
                throw new ApiException(ApiError.Invalid("password", "required"));
            }

            var raw = await Send("POST", "/password-reset/confirm", new JObject { ["email"] = email.Trim(), ["code"] = code.Trim(), ["password"] = newPassword }, ct).ConfigureAwait(false);
            return new PasswordResetResult { Ok = (bool?)raw["ok"] ?? false, LoggedOut = (bool?)raw["loggedOut"] ?? false, Raw = raw };
        }

        public async Task<EmailCodeSent> RequestVerifyCodeAsync(string email, CancellationToken ct = default)
        {
            Require("email", email);
            var raw = await Send("POST", "/email-verify/request", new JObject { ["email"] = email.Trim(), ["lang"] = _client.Language }, ct).ConfigureAwait(false);
            return Sent(raw, email.Trim());
        }

        public async Task<bool> ConfirmVerifyCodeAsync(string email, string code, CancellationToken ct = default)
        {
            Require("email", email);
            Require("code", code);
            var raw = await Send("POST", "/email-verify/confirm", new JObject { ["email"] = email.Trim(), ["code"] = code.Trim() }, ct).ConfigureAwait(false);
            return (bool?)raw["verified"] ?? false;
        }

        public async Task<EmailStatus> StatusAsync(CancellationToken ct = default)
        {
            var raw = await Call("base_email_status", new JObject(), RpcCallOptions.Read, ct).ConfigureAwait(false);
            return new EmailStatus
            {
                Email = (string)raw["email"] ?? string.Empty,
                Verified = (bool?)raw["verified"] ?? false,
                UnverifiedLogin = (bool?)raw["unverifiedLogin"] ?? true,
                VerifyEnabled = (bool?)raw["verifyEnabled"] ?? false,
                Raw = raw,
            };
        }

        public async Task<EmailCodeSent> SendVerificationAsync(CancellationToken ct = default)
        {
            var raw = await Call("base_email_verify_send", new JObject { ["lang"] = _client.Language }, RpcCallOptions.Write, ct).ConfigureAwait(false);
            return Sent(raw, (string)raw["email"]);
        }

        public async Task<bool> ConfirmVerificationAsync(string code, CancellationToken ct = default)
        {
            Require("code", code);
            var raw = await Call("base_email_verify_confirm", new JObject { ["code"] = code.Trim() }, RpcCallOptions.Write, ct).ConfigureAwait(false);
            return (bool?)raw["verified"] ?? false;
        }

        private static void Require(string field, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ApiException(ApiError.Invalid(field, "required"));
            }
        }

        private static EmailCodeSent Sent(JObject raw, string email) => new EmailCodeSent
        {
            Sent = (bool?)raw["sent"] ?? false,
            Email = email ?? string.Empty,
            ExpiresIn = (int?)raw["expiresIn"] ?? 0,
            ResendAfter = (int?)raw["resendAfter"] ?? 0,
            CodeLength = (int?)raw["codeLength"] ?? 0,
            Raw = raw,
        };

        private string BaseUrl()
        {
            var o = _client.Options;
            return o.Scheme + "://" + o.Host + ":" + o.Port + PathPrefix;
        }

        private async Task<JObject> Send(string method, string path, JObject body, CancellationToken ct)
        {
            var headers = new Dictionary<string, string>
            {
                ["Authorization"] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(_client.Options.ServerKey + ":")),
                ["Accept"] = "application/json",
            };
            HttpGetResult res;
            try
            {
                res = await Http.SendAsync(method, BaseUrl() + path, body?.ToString(Formatting.None), headers, _client.Options.TimeoutSeconds, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw new ApiException(ApiError.Timeout(_client.Options.TimeoutSeconds));
            }
            catch (Exception e)
            {
                throw new ApiException(ApiError.Network(e.Message), e);
            }

            JObject json = null;
            try
            {
                json = string.IsNullOrWhiteSpace(res.Body) ? new JObject() : JObject.Parse(res.Body);
            }
            catch (JsonException)
            {
            }

            if (res.Status >= 200 && res.Status < 300 && json != null)
            {
                return json;
            }

            throw new ApiException(ParseError(json, res.Status, res.Body));
        }

        internal ApiError ParseError(JObject json, long status, string body)
        {
            var code = json == null ? null : (string)json["error"] ?? (string)json["code"];
            if (string.IsNullOrEmpty(code))
            {
                return new ApiError(ErrorParser.CodeForStatus(status, body), status, string.Empty) { Raw = body };
            }

            var field = (string)json["field"];
            var message = string.Empty;
            int? retry = null;
            if (_client.Errors.TryResolve(code, null, out var entry, out var filled))
            {
                message = filled;
                retry = entry.RetryAfterSeconds;
            }

            return new ApiError(code, status, message, null, retry, field, _client.Language) { Raw = body };
        }

        private async Task<JObject> Call(string id, JObject body, RpcCallOptions options, CancellationToken ct)
        {
            var text = await _client.CallRpcAsync(id, body.ToString(Formatting.None), options, ct).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? new JObject() : JObject.Parse(text);
        }
    }
}

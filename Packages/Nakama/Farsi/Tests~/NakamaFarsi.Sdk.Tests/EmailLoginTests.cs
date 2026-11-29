using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NakamaFarsi.Sdk.Auth;
using Newtonsoft.Json.Linq;
using Xunit;

namespace NakamaFarsi.Sdk.Tests
{
    public class EmailLoginTests
    {
        private sealed class FakeSend : IHttpSend
        {
            public readonly List<(string Method, string Url, string Body, IDictionary<string, string> Headers)> Calls = new List<(string, string, string, IDictionary<string, string>)>();
            public readonly Queue<HttpGetResult> Answers = new Queue<HttpGetResult>();

            public Task<HttpGetResult> SendAsync(string method, string url, string body, IDictionary<string, string> headers, int timeoutSeconds, CancellationToken ct)
            {
                Calls.Add((method, url, body, headers));
                return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue() : new HttpGetResult(200, "{}", null, null));
            }
        }

        private sealed class CatalogGet : IHttpGet
        {
            public Task<HttpGetResult> GetAsync(string url, IDictionary<string, string> headers, int timeoutSeconds, CancellationToken ct)
            {
                var body = "{\"lang\":\"fa\",\"cacheSeconds\":86400,\"errors\":{\"EMAIL_CODE_EXPIRED\":{\"status\":400,\"message\":\"کد منقضی شده. کد تازه بخواهید.\"}}}";
                return Task.FromResult(new HttpGetResult(200, body, null, null));
            }
        }

        private static (NakamaFarsiClient Client, FakeSend Http, FakeTransport Rpc) Make()
        {
            var clock = new FakeClock();
            var transport = new FakeTransport("http");
            var options = new NakamaFarsiOptions { UseSocket = false, Scheme = "https", Host = "api.example.com", Port = 443, ServerKey = "k1" };
            var client = new NakamaFarsiClient(options, Jwt.StoreWithSession(clock.UtcNow), clock: clock, http: new CatalogGet(), httpTransport: transport, socketTransport: transport);
            var http = new FakeSend();
            client.Email.Http = http;
            return (client, http, transport);
        }

        [Fact]
        public async Task LoginMethodsUseTheServerKeyAndReadTheGoogleIds()
        {
            var (client, http, _) = Make();
            http.Answers.Enqueue(new HttpGetResult(200, "{\"methods\":{\"device\":true,\"google\":true,\"steam\":false},\"google\":{\"web\":\"w.apps\",\"android\":\"a.apps\"},\"email\":{\"unverifiedLogin\":false,\"reset\":true,\"verify\":true,\"codeLength\":6}}", null, null));
            var m = await client.Email.LoginMethodsAsync();
            Assert.True(m.IsEnabled("google"));
            Assert.False(m.IsEnabled("steam"));
            Assert.False(m.IsEnabled("apple"));
            Assert.Equal("w.apps", m.GoogleWebClientId);
            Assert.Equal("a.apps", m.GoogleAndroidClientId);
            Assert.Equal(string.Empty, m.GoogleIosClientId);
            Assert.False(m.UnverifiedLogin);
            Assert.True(m.PasswordReset);
            Assert.Equal(6, m.CodeLength);
            var call = http.Calls[0];
            Assert.Equal("GET", call.Method);
            Assert.Equal("https://api.example.com:443/v2/login/methods", call.Url);
            Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("k1:")), call.Headers["Authorization"]);
        }

        [Fact]
        public async Task PasswordResetSendsTheBodyAndReadsTheAnswer()
        {
            var (client, http, _) = Make();
            http.Answers.Enqueue(new HttpGetResult(200, "{\"sent\":true,\"expiresIn\":900,\"resendAfter\":60,\"codeLength\":6}", null, null));
            var sent = await client.Email.RequestPasswordResetAsync(" a@b.com ");
            Assert.True(sent.Sent);
            Assert.Equal(60, sent.ResendAfter);
            var body = JObject.Parse(http.Calls[0].Body);
            Assert.Equal("a@b.com", (string)body["email"]);
            Assert.Equal("fa", (string)body["lang"]);
            Assert.EndsWith("/v2/login/password-reset/request", http.Calls[0].Url);

            http.Answers.Enqueue(new HttpGetResult(200, "{\"ok\":true,\"loggedOut\":true}", null, null));
            var done = await client.Email.ConfirmPasswordResetAsync("a@b.com", "123456", "newpass123");
            Assert.True(done.Ok && done.LoggedOut);
            Assert.Equal("newpass123", (string)JObject.Parse(http.Calls[1].Body)["password"]);
        }

        [Fact]
        public async Task ServerErrorsKeepTheCodeAndUseTheCatalogText()
        {
            var (client, http, _) = Make();
            await client.RefreshErrorCatalogAsync();
            http.Answers.Enqueue(new HttpGetResult(400, "{\"error\":\"EMAIL_CODE_EXPIRED\",\"message\":\"the code has expired\",\"field\":\"code\"}", null, null));
            var e = await Assert.ThrowsAsync<ApiException>(() => client.Email.ConfirmPasswordResetAsync("a@b.com", "1", "newpass123"));
            Assert.Equal("EMAIL_CODE_EXPIRED", e.Error.Code);
            Assert.Equal(400, e.Error.Status);
            Assert.Equal("code", e.Error.Field);
            Assert.Equal("کد منقضی شده. کد تازه بخواهید.", e.Error.Message);

            http.Answers.Enqueue(new HttpGetResult(429, "{\"error\":\"EMAIL_TOO_SOON\",\"message\":\"try again in 50 seconds\"}", null, null));
            e = await Assert.ThrowsAsync<ApiException>(() => client.Email.RequestVerifyCodeAsync("a@b.com"));
            Assert.Equal("EMAIL_TOO_SOON", e.Error.Code);
            Assert.True(e.Error.IsRetryable);

            http.Answers.Enqueue(new HttpGetResult(502, "<html>bad gateway</html>", null, null));
            e = await Assert.ThrowsAsync<ApiException>(() => client.Email.LoginMethodsAsync());
            Assert.Equal("HTTP_502", e.Error.Code);
        }

        [Fact]
        public async Task EmptyInputIsRefusedBeforeTheNetwork()
        {
            var (client, http, _) = Make();
            await Assert.ThrowsAsync<ApiException>(() => client.Email.RequestPasswordResetAsync(" "));
            await Assert.ThrowsAsync<ApiException>(() => client.Email.ConfirmPasswordResetAsync("a@b.com", "1", ""));
            await Assert.ThrowsAsync<ApiException>(() => client.LoginWithGoogleAsync(""));
            await Assert.ThrowsAsync<ApiException>(() => client.LinkGoogleAsync(" "));
            Assert.Empty(http.Calls);
        }

        [Fact]
        public async Task VerificationUsesTheSessionRpcs()
        {
            var (client, _, rpc) = Make();
            rpc.Answers.Enqueue("{\"email\":\"a@b.com\",\"verified\":false,\"unverifiedLogin\":true,\"verifyEnabled\":true}");
            var st = await client.Email.StatusAsync();
            Assert.Equal("a@b.com", st.Email);
            Assert.False(st.Verified);
            rpc.Answers.Enqueue("{\"sent\":true,\"email\":\"a@b.com\",\"expiresIn\":900,\"resendAfter\":60,\"codeLength\":6}");
            var sent = await client.Email.SendVerificationAsync();
            Assert.Equal("a@b.com", sent.Email);
            rpc.Answers.Enqueue("{\"verified\":true,\"email\":\"a@b.com\"}");
            Assert.True(await client.Email.ConfirmVerificationAsync("۱۲۳۴۵۶"));
            Assert.Equal("base_email_status", rpc.Calls[0].Id);
            Assert.Equal("base_email_verify_send", rpc.Calls[1].Id);
            Assert.Equal("base_email_verify_confirm", rpc.Calls[2].Id);
        }
    }
}

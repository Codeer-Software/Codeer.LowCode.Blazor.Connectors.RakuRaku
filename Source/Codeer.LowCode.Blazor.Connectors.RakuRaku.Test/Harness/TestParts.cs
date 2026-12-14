using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.DataIO;
using Codeer.LowCode.Blazor.DataIO.Db;
using Codeer.LowCode.Blazor.DbAccess;
using Codeer.LowCode.Blazor.DesignLogic;
using Codeer.LowCode.Blazor.Repository;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Match;
using Codeer.LowCode.Blazor.SystemSettings;
using System.Globalization;
using System.Net;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness
{
    /// <summary>
    /// テストで使う DbAccessor (コネクターは Connectors で渡す)。表の定義のキャッシュを持たない
    /// (DbAccessor の既定のキャッシュはプロセスで 1 つなので、同じデータソース名でメタ情報の違うテストの間で定義が混ざらないようにする)。
    /// </summary>
    public sealed class TestDbAccessor(DataSource[] dataSources) : DbAccessor(dataSources)
    {
        public override DbTableDefinitionCache? DbTableDefinitionCache => null;
    }

    /// <summary>偽の時計。待つと時刻が進む (実際には待たない)。</summary>
    public sealed class FakeClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);
        public List<TimeSpan> Delays { get; } = new();

        public Task Delay(TimeSpan span)
        {
            lock (Delays) Delays.Add(span);
            Now += span;
            return Task.CompletedTask;
        }

        internal HanbaiRateLimiter CreateLimiter(int limit) => new(limit) { Now = () => Now, Delay = Delay };
    }

    /// <summary>送った要求の記録。</summary>
    public sealed record SentRequest(HttpMethod Method, Uri Uri, string? Token, string? ContentType, string Body);

    /// <summary>
    /// 偽の HTTP。決めた順に応答を返し (無くなったら例外)、送られた要求を記録する。
    /// </summary>
    public sealed class FakeHanbai : HttpMessageHandler
    {
        readonly Queue<Func<SentRequest, HttpResponseMessage>> _responses = new();

        public List<SentRequest> Sent { get; } = new();

        public FakeHanbai Respond(Func<SentRequest, HttpResponseMessage> response)
        {
            _responses.Enqueue(response);
            return this;
        }

        public FakeHanbai Respond(HttpStatusCode status, string body, string contentType = "application/json", int? retryAfterSeconds = null)
            => Respond(_ =>
            {
                var message = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, contentType) };
                if (retryAfterSeconds != null) message.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds.Value));
                return message;
            });

        public FakeHanbai Csv(string csv) => Respond(HttpStatusCode.OK, csv, "text/csv");

        /// <summary>成功の JSON。properties は status・code の後ろに足すプロパティ ("\"id\":\"5\"" など)。</summary>
        public FakeHanbai Success(string properties = "")
            => Respond(HttpStatusCode.OK, "{\"status\":\"success\",\"code\":\"200\"" + (properties.Length == 0 ? string.Empty : "," + properties) + "}");

        public FakeHanbai Error(int status, string code = "100", string msg = "エラー")
            => Respond((HttpStatusCode)status, $"{{\"status\":\"error\",\"code\":\"{status}\",\"errors\":{{\"code\":\"{code}\",\"msg\":\"{msg}\"}}}}");

        public FakeHanbai Throw(Exception exception) => Respond(_ => throw exception);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var sent = new SentRequest(request.Method, request.RequestUri!,
                request.Headers.TryGetValues(HanbaiApi.TokenHeader, out var tokens) ? tokens.Single() : null,
                request.Content?.Headers.ContentType?.ToString(), body);
            lock (Sent) Sent.Add(sent);
            Func<SentRequest, HttpResponseMessage> next;
            lock (_responses)
            {
                if (_responses.Count == 0) throw new InvalidOperationException("No more fake responses: " + request.RequestUri);
                next = _responses.Dequeue();
            }
            return next(sent);
        }
    }

    /// <summary>TestServer がサーバー側で切った接続 (OperationCanceledException など) を、実際の通信と同じ HttpRequestException にする。</summary>
    sealed class AbortAsHttpRequestExceptionHandler : DelegatingHandler
    {
        public AbortAsHttpRequestExceptionHandler(HttpMessageHandler inner) : base(inner) { }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                return await base.SendAsync(request, cancellationToken);
            }
            catch (Exception e) when (e is not HttpRequestException && !cancellationToken.IsCancellationRequested)
            {
                throw new HttpRequestException("The connection was closed by the server: " + e.Message, e);
            }
        }
    }

    /// <summary>テストの共通の道具。</summary>
    public static class TestUtil
    {
        public const string DataSourceName = "RR";

        /// <summary>一時フォルダ (デザインのプロジェクトのつもり)。</summary>
        public static string CreateTempProject()
        {
            var dir = Path.Combine(Path.GetTempPath(), "RakuRakuConnectorTest", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void DeleteDirectory(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public static void WriteMetadata(string projectDirectory, string json, string dataSourceName = DataSourceName)
            => DesignDataFileManager.WriteProjectServerFile(projectDirectory, HanbaiMetadataFile.GetFileName(dataSourceName), Encoding.UTF8.GetBytes(json));

        public static string? ReadMetadata(string projectDirectory, string dataSourceName = DataSourceName)
            => DesignDataFileManager.ReadProjectServerFile(projectDirectory, HanbaiMetadataFile.GetFileName(dataSourceName)) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

        internal static HanbaiConnectionSettings Settings(string connectionString, string name = DataSourceName)
            => HanbaiConnectionSettings.FromDataSource(new DataSource { Name = name, DataSourceType = DataSourceType.Connector, ConnectionString = connectionString })!;

        public static FieldValueMatchCondition Match(string variable, MatchComparison comparison, object? value)
            => new() { SearchTargetVariable = variable, Comparison = comparison, Value = value == null ? new NullValue() : value as MultiTypeValue ?? MultiTypeValue.Create(value) };

        public static MatchConditionBase Not(MatchConditionBase condition)
        {
            var not = MultiMatchCondition.And(condition);
            ((MultiMatchCondition)not).IsNot = true;
            return not;
        }

        public static string Id(ModuleData data) => ((IdFieldData)data.Fields["Id"]).Value!;

        public static T? Field<T>(ModuleData data, string name) where T : FieldDataBase
            => data.Fields.TryGetValue(name, out var value) ? (T)value : null;

        public static string? Text(ModuleData data, string name) => Field<TextFieldData>(data, name)?.Value;

        public static decimal? Number(ModuleData data, string name) => Field<NumberFieldData>(data, name)?.Value;

        public static string? KeyText(object? value) => value switch
        {
            null => null,
            decimal d => (d / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };

        public static RakuRakuException? FindRakuRakuException(Exception? e)
        {
            for (; e != null; e = e.InnerException) if (e is RakuRakuException r) return r;
            return null;
        }

        public static ModuleSubmitData Update(string module, string id, params (string Name, FieldDataBase Data)[] fields)
        {
            var data = new ModuleData { Name = module };
            data.Fields["Id"] = new IdFieldData { Value = id };
            foreach (var (name, value) in fields) data.Fields[name] = value;
            return new ModuleSubmitData { ModuleName = module, Id = id, Update = new() { data } };
        }

        public static ModuleSubmitData Add(string module, params (string Name, FieldDataBase Data)[] fields)
        {
            var data = new ModuleData { Name = module };
            var id = IdFieldData.NewId();
            data.Fields["Id"] = id;
            foreach (var (name, value) in fields) data.Fields[name] = value;
            return new ModuleSubmitData { ModuleName = module, Id = id.Value!, Add = new() { data } };
        }

        public static ModuleSubmitData Delete(string module, string id)
            => new() { ModuleName = module, Delete = new() { new ModuleDeleteInfo { ModuleName = module, Id = id } } };
    }
}

using Codeer.LowCode.Blazor.Connectors.RakuRaku.Server;
using Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness;
using Codeer.LowCode.Blazor.DesignLogic;
using Codeer.LowCode.Blazor.Repository;
using Codeer.LowCode.Blazor.Repository.Data;
using RakuRaku.Mock;
using System.Globalization;
using static Codeer.LowCode.Blazor.Connectors.RakuRaku.Test.Harness.TestUtil;

namespace Codeer.LowCode.Blazor.Connectors.RakuRaku.Test
{
    /// <summary>
    /// モック + 本物のコネクター + 本体の ModuleDataIO での書き込み: 追加・更新・楽観ロック・削除 (物理削除・行の閲覧条件・絞込み)・読み取り専用の列・失敗の伝わり方。
    /// </summary>
    [SetUICulture("en-US")]
    [NonParallelizable]
    [TestFixture(false)]
    [TestFixture(true)]
    public class MockWriteTest
    {
        readonly bool _useView;
        MockHarness _h = null!;

        /// <param name="useView">接続文字列の UseRecordViewApi (更新の前の確かめにレコード参照 API を使うか)。</param>
        public MockWriteTest(bool useView) => _useView = useView;

        [SetUp]
        public async Task SetUp() => _h = await MockHarness.StartAsync(useRecordViewApi: _useView);

        [TearDown]
        public async Task TearDown() => await _h.DisposeAsync();

        MockRecord Customer(long id) => _h.Customers.Records.Single(e => e.Id == id);

        [Test]
        public async Task 追加は登録APIで返ったIDがキーになる()
        {
            var results = await _h.SubmitAsync(Add("Order",
                ("Title", new TextFieldData { Value = "新しい受注" }),
                ("Customer", new LinkFieldData { Value = "2" }),
                ("Amount", new NumberFieldData { Value = 12345.5m }),
                ("OrderDate", new DateFieldData { Value = new DateOnly(2026, 4, 2) }),
                ("DueAt", new DateTimeFieldData { Value = new DateTime(2026, 4, 30, 17, 30, 0) }),
                ("VisitTime", new TimeFieldData { Value = new TimeOnly(9, 5, 0) }),
                //計算の列 (読み取り専用) は作成では黙って外す
                ("TaxIncluded", new NumberFieldData { Value = 1m })));
            Assert.That(results.Single().ExceptionMessage, Is.Null.Or.Empty);

            var record = _h.Orders.Records.Last();
            Assert.That(record.Id, Is.EqualTo(16));
            Assert.That(record.Get("1102"), Is.EqualTo("新しい受注"));
            Assert.That(record.Get("1103"), Is.EqualTo("2"));
            Assert.That(record.Get("1104"), Is.EqualTo("12345.5"));
            Assert.That(record.Get("1105"), Is.EqualTo("2026-04-02"));
            Assert.That(record.Get("1106"), Is.EqualTo("2026-04-30 17:30:00"));
            Assert.That(record.Get("1108"), Is.EqualTo("09:05:00"));

            var regist = MockHarness.Body(_h.Requests("apirecord/regist").Single());
            Assert.That(regist["dbSchemaId"]!.GetValue<string>(), Is.EqualTo("102"));
            Assert.That(regist["values"]!.AsObject().Select(e => e.Key), Is.EquivalentTo(new[] { "1102", "1103", "1104", "1105", "1106", "1108" }));

            //読み直すと同じ値
            var data = (await _h.GetByIdAsync("Order", "16"))!;
            Assert.That(Text(data, "Title"), Is.EqualTo("新しい受注"));
            Assert.That(Number(data, "TaxIncluded"), Is.EqualTo(decimal.Floor(12345.5m * 1.1m)));
        }

        [Test]
        public async Task 更新は先に読んで確かめてから更新APIで書く()
        {
            var results = await _h.SubmitAsync(Update("Customer", "2",
                ("Region", new TextFieldData { Value = "神戸" }),
                ("Credit", new NumberFieldData { Value = null })));
            Assert.That(results.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(Customer(2).Get("1004"), Is.EqualTo("神戸"));
            Assert.That(Customer(2).Get("1005"), Is.Null);

            var update = MockHarness.Body(_h.Requests("apirecord/update").Single());
            Assert.That(update["id"]!.GetValue<string>(), Is.EqualTo("2"));
            //null は空の文字で消す
            Assert.That(update["values"]!["1005"]!.GetValue<string>(), Is.EqualTo(string.Empty));
            Assert.That(_h.Requests("apirecord/delete"), Is.Empty);
        }

        [Test]
        public async Task 読み取り専用の列の更新は送る前にエラー()
        {
            var results = await _h.SubmitAsync(Update("Order", "1", ("TaxIncluded", new NumberFieldData { Value = 1m })));
            Assert.That(results.Single().ExceptionMessage, Does.Contain("read-only"));
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 楽観ロックは更新日時で確かめる()
        {
            var version = Customer(3).UpdateDate;
            OptimisticLockingFieldData Lock(DateTime value) => new() { Value = MultiTypeValue.Create(value) };

            //読んだときの版で書ける
            var ok = await _h.SubmitAsync(Update("CustomerLocked", "3", ("Name", new TextFieldData { Value = "試験電機株式会社 (更新)" }), (SystemFieldNames.OptimisticLocking, Lock(version))));
            Assert.That(ok.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(Customer(3).Get("1002"), Is.EqualTo("試験電機株式会社 (更新)"));
            Assert.That(Customer(3).UpdateDate, Is.GreaterThan(version));

            //古い版では書かない (競合)
            _h.ClearRequests();
            var ng = await _h.SubmitAsync(Update("CustomerLocked", "3", ("Name", new TextFieldData { Value = "上書き" }), (SystemFieldNames.OptimisticLocking, Lock(version))));
            Assert.That(ng.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(Customer(3).Get("1002"), Is.EqualTo("試験電機株式会社 (更新)"));
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 版が空の行の楽観ロック()
        {
            //顧客 7 は取引開始日 (版の列) が空。空の版で書ける
            var ok = await _h.SubmitAsync(Update("CustomerLockedBySince", "7", ("Name", new TextFieldData { Value = "架空フーズ (更新)" }),
                (SystemFieldNames.OptimisticLocking, new OptimisticLockingFieldData())));
            Assert.That(ok.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(Customer(7).Get("1002"), Is.EqualTo("架空フーズ (更新)"));

            //顧客 1 は取引開始日がある。空の版では書かない
            _h.ClearRequests();
            var ng = await _h.SubmitAsync(Update("CustomerLockedBySince", "1", ("Name", new TextFieldData { Value = "上書き" }),
                (SystemFieldNames.OptimisticLocking, new OptimisticLockingFieldData())));
            Assert.That(ng.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(Customer(1).Get("1002"), Is.EqualTo("架空商事株式会社"));
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 論理削除のモジュールは削除済みの行を読まず更新もせず削除は削除日時の更新()
        {
            //顧客 9 は削除済み
            Assert.That(await _h.IdsAsync("CustomerSoft"), Has.Count.EqualTo(11).And.Not.Contain("9"));
            Assert.That(await _h.GetByIdAsync("CustomerSoft", "9"), Is.Null);

            _h.ClearRequests();
            var deleted = await _h.SubmitAsync(Update("CustomerSoft", "9", ("Region", new TextFieldData { Value = "神戸" })));
            Assert.That(deleted.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(_h.Requests("apirecord/update"), Is.Empty, "削除済みでないことを先に読んで確かめる");
            Assert.That(Customer(9).Get("1004"), Is.EqualTo("仙台"));

            //削除は削除日時を書く更新 (削除の API は呼ばない)
            var result = await _h.SubmitAsync(Delete("CustomerSoft", "4"));
            Assert.That(result.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(Customer(4).Get("1008"), Is.Not.Null);
            Assert.That(MockHarness.Body(_h.Requests("apirecord/update").Single())["values"]!.AsObject().Select(e => e.Key), Does.Contain("1008"));
            Assert.That(_h.Requests("apirecord/delete"), Is.Empty);
            Assert.That(await _h.IdsAsync("CustomerSoft"), Has.Count.EqualTo(10).And.Not.Contain("4"));

            //削除済みの行は、もう一度削除しても書かない
            _h.ClearRequests();
            var again = await _h.SubmitAsync(Delete("CustomerSoft", "4"));
            Assert.That(again.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 絞込みのある表では絞込みの外のレコードをIdで更新できない()
        {
            //顧客 4 は休止なので、絞込み (取引中) の表には無い
            var outside = await _h.SubmitAsync(Update("ActiveCustomer", "4", ("Region", new TextFieldData { Value = "神戸" })));
            Assert.That(outside.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
            Assert.That(Customer(4).Get("1004"), Is.EqualTo("名古屋"));
            //絞込みの表では、レコード参照 API は使わない
            Assert.That(_h.Views, Is.Empty);

            var inside = await _h.SubmitAsync(Update("ActiveCustomer", "3", ("Region", new TextFieldData { Value = "横浜" })));
            Assert.That(inside.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(Customer(3).Get("1004"), Is.EqualTo("横浜"));
        }

        [Test]
        public async Task 更新の前の確かめはUseRecordViewApiのときだけレコード参照APIを使う()
        {
            var results = await _h.SubmitAsync(Update("Customer", "2", ("Region", new TextFieldData { Value = "神戸" })));
            Assert.That(results.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(_h.Views, _useView ? Is.Not.Empty : Is.Empty);
        }

        [Test]
        public async Task 無いレコードの更新は失敗()
        {
            var results = await _h.SubmitAsync(Update("Customer", "999", ("Region", new TextFieldData { Value = "神戸" })));
            Assert.That(results.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(_h.Requests("apirecord/update"), Is.Empty);
        }

        [Test]
        public async Task 削除は先に読んでから削除APIで消す()
        {
            var results = await _h.SubmitAsync(Delete("Customer", "12"));
            Assert.That(results.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(_h.Customers.Records.Any(e => e.Id == 12), Is.False);
            var delete = MockHarness.Body(_h.Requests("apirecord/delete").Single());
            Assert.That((delete["dbSchemaId"]!.GetValue<string>(), delete["id"]!.GetValue<string>()), Is.EqualTo(("101", "12")));
            Assert.That(_useView ? _h.Views : _h.Exports, Is.Not.Empty);
            Assert.That(await _h.GetByIdAsync("Customer", "12"), Is.Null);
            Assert.That(await _h.IdsAsync("Customer"), Has.Count.EqualTo(11));
        }

        [Test]
        public async Task 行の閲覧条件に合わない行は削除しない()
        {
            //顧客 2 は大阪 (CustomerTokyo の行の閲覧条件 = 東京 に合わない)
            await _h.SubmitAsync(Delete("CustomerTokyo", "2"));
            Assert.That(_h.Customers.Records.Any(e => e.Id == 2), Is.True);
            Assert.That(_h.Requests("apirecord/delete"), Is.Empty);

            //東京の顧客は消せる
            var results = await _h.SubmitAsync(Delete("CustomerTokyo", "3"));
            Assert.That(results.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(_h.Customers.Records.Any(e => e.Id == 3), Is.False);
            Assert.That(_h.Requests("apirecord/delete"), Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 絞込みのある表では絞込みの外のレコードを削除しない()
        {
            //顧客 4 は休止なので、絞込み (取引中) の表には無い
            await _h.SubmitAsync(Delete("ActiveCustomer", "4"));
            Assert.That(_h.Customers.Records.Any(e => e.Id == 4), Is.True);
            Assert.That(_h.Requests("apirecord/delete"), Is.Empty);

            var results = await _h.SubmitAsync(Delete("ActiveCustomer", "5"));
            Assert.That(results.Single().ExceptionMessage, Is.Null.Or.Empty);
            Assert.That(_h.Customers.Records.Any(e => e.Id == 5), Is.False);
        }

        [Test]
        public async Task 無いレコードの削除は何も送らない()
        {
            await _h.SubmitAsync(Delete("Customer", "999"));
            Assert.That(_h.Requests("apirecord/delete"), Is.Empty);
            Assert.That(_h.Customers.Records, Has.Count.EqualTo(12));
        }

        [Test]
        public async Task 削除の後に接続が切れたら結果不明で送り直さない()
        {
            _h.Mock.FailNext(new MockFault(MockFaultKind.AbortAfterProcessing, PathContains: "apirecord/delete"));
            var results = await _h.SubmitAsync(Delete("Customer", "12"));
            Assert.That(results.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(_h.Customers.Records.Any(e => e.Id == 12), Is.False);
            Assert.That(_h.Requests("apirecord/delete"), Has.Count.EqualTo(1));

            _h.Mock.FailNext(new MockFault(MockFaultKind.AbortAfterProcessing, PathContains: "apirecord/delete"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.DeleteAsync(new DataIO.Connectors.ConnectorDeleteCommand
            {
                TableName = "Customers",
                Key = new() { new DataIO.Connectors.ConnectorColumnValue { ColumnName = "Id", Value = 11m } },
            }));
            Assert.That(e!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
            Assert.That(e.Message, Does.Not.Contain(MockRakuRakuHanbai.ApiToken).And.Not.Contain("localhost"));
        }

        [Test]
        public async Task 楽楽販売の入力エラーは文言に詳細を入れる()
        {
            //件名は必須
            var results = await _h.SubmitAsync(Add("Order", ("Amount", new NumberFieldData { Value = 1m })));
            Assert.That(results.Single().ExceptionMessage, Does.Contain("1102").And.Contain("必須項目です"));
            Assert.That(_h.Orders.Records, Has.Count.EqualTo(15));
        }

        [Test]
        public async Task 書いた後に接続が切れたら結果不明で書いた行は送り直さない()
        {
            _h.Mock.FailNext(new MockFault(MockFaultKind.AbortAfterProcessing, PathContains: "apirecord/regist"));
            var results = await _h.SubmitAsync(Add("Order", ("Title", new TextFieldData { Value = "切断される受注" })));
            Assert.That(results.Single().ExceptionMessage, Is.Not.Null.And.Not.Empty);
            //モックは書いている (送り直していないので 1 件だけ)
            Assert.That(_h.Orders.Records.Count(e => e.Get("1102") == "切断される受注"), Is.EqualTo(1));
            Assert.That(_h.Requests("apirecord/regist"), Has.Count.EqualTo(1));

            //コネクターの例外は結果不明
            _h.Mock.FailNext(new MockFault(MockFaultKind.AbortAfterProcessing, PathContains: "apirecord/regist"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.InsertAsync(new DataIO.Connectors.ConnectorInsertCommand
            {
                TableName = "Orders",
                Values = new() { new DataIO.Connectors.ConnectorColumnValue { ColumnName = "Title", Value = "結果不明" } },
                KeyColumnNames = new() { "Id" },
            }));
            Assert.That(e!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
        }

        [Test]
        public async Task 書き込みの5xxは結果不明で送り直さない()
        {
            _h.Mock.FailNext(new MockFault(MockFaultKind.Status, 503, PathContains: "apirecord/update"));
            var e = Assert.ThrowsAsync<RakuRakuException>(() => _h.Connector.UpdateAsync(new DataIO.Connectors.ConnectorUpdateCommand
            {
                TableName = "Customers",
                Key = new() { new DataIO.Connectors.ConnectorColumnValue { ColumnName = "Id", Value = 1m } },
                Values = new() { new DataIO.Connectors.ConnectorColumnValue { ColumnName = "Region", Value = "横浜" } },
            }));
            Assert.That(e!.Kind, Is.EqualTo(RakuRakuErrorKind.WriteResultUnknown));
            Assert.That(_h.Requests("apirecord/update"), Has.Count.EqualTo(1));
            await Task.CompletedTask;
        }

        [Test]
        public async Task キーの型はNumberで返す()
        {
            var result = await _h.Connector.InsertAsync(new DataIO.Connectors.ConnectorInsertCommand
            {
                TableName = "Customers",
                Values = new() { new DataIO.Connectors.ConnectorColumnValue { ColumnName = "Name", Value = "新規顧客" } },
                KeyColumnNames = new() { "Id" },
            });
            Assert.That(result.KeyValues, Is.EqualTo(new object[] { 13m }));
            Assert.That(_h.Customers.Records.Last().Get("1002"), Is.EqualTo("新規顧客"));
            Assert.That(Convert.ToString(result.KeyValues[0], CultureInfo.InvariantCulture), Is.EqualTo("13"));
        }
    }
}

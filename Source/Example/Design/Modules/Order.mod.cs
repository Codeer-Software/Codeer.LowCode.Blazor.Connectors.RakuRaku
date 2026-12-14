//楽楽精算 (見本): この受注を楽楽精算のプロジェクト マスタへ登録する (取込の予約) と、その状況の照会。
//送るのはサーバー (LowCodeApp.Server/Controllers/SeisanProjectController.cs)。予約の処理 ID はこの画面を開いている間だけ持つ (閉じたら楽楽精算の画面で確かめる)。
string seisanProcessId = "";

void DetailLayoutDesign_OnAfterInitialization()
{
    SeisanReserveButton.IsVisible = !this.IsNewData;
    SeisanStatusButton.IsVisible = false;
}

void SeisanReserveButton_OnClick()
{
    if (this.IsModified)
    {
        SeisanResult.Text = "変更を保存してから登録してください (保存した内容を送ります)。";
        return;
    }
    var args = new JsonObject();
    args.Id = Id.Value;
    var ret = WebApiService.Post("api/rakuraku/seisan/project/reserve", args);
    SeisanResult.Text = ret.JsonObject.message;
    if (ret.JsonObject.status == "Failed") return;
    //予約が受け付けられた・受け付けられたか分からない (Unknown) ときは、この画面から送り直さない (二重に取り込まないため)
    SeisanReserveButton.IsEnabled = false;
    seisanProcessId = ret.JsonObject.processId;
    SeisanStatusButton.IsVisible = seisanProcessId != "";
}

void SeisanStatusButton_OnClick()
{
    var ret = WebApiService.Get("api/rakuraku/seisan/project/status/" + seisanProcessId);
    SeisanResult.Text = ret.JsonObject.message;
}

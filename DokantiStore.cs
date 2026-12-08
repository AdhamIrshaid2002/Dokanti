using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;

public record LoginRequest(string? Username, string? Password);
public record PasswordRequest(string? CurrentPassword, string? NewPassword);
public record CreateShopRequest(string? ShopName, string? Username, string? Password);
public record EnabledRequest(bool Enabled);
public record ResetRequest(string? Password);
public record ShopSettingsRequest(string? ShopName, string? NewBranch);
public record SaveRequest(long Revision, Guid OperationId, JsonElement State);
public sealed class Account {
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Username { get; set; } = "";
    public string Role { get; set; } = "Owner";
    public string ShopName { get; set; } = "";
    public string Hash { get; set; } = "";
    public string Stamp { get; set; } = Guid.NewGuid().ToString("N");
    public bool Enabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public object Public(string? currentShopName = null) => new { id = Id, username = Username, role = Role, shopName = currentShopName ?? ShopName, enabled = Enabled, createdAt = CreatedAt };
}
public sealed class ShopData {
    public long Revision { get; set; }
    public Guid LastOperation { get; set; }
    public JsonElement State { get; set; }
}
public sealed class DokantiStore {
    readonly object gate = new();
    readonly string accountsPath, shopDir;
    readonly PasswordHasher<Account> hasher = new();
    readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    List<Account> accounts;
    public DokantiStore(string dir, string? initialPassword) {
        accountsPath = Path.Combine(dir,"accounts.json"); shopDir = Path.Combine(dir,"shops"); Directory.CreateDirectory(shopDir);
        accounts = File.Exists(accountsPath) ? JsonSerializer.Deserialize<List<Account>>(File.ReadAllText(accountsPath),json) ?? throw new InvalidDataException("Invalid accounts file") : new();
        if (accounts.Count == 0) {
            var generated = string.IsNullOrWhiteSpace(initialPassword);
            var pw = generated ? Convert.ToHexString(RandomNumberGenerator.GetBytes(12)) + "!a" : initialPassword!;
            if (!ValidPassword(pw)) throw new InvalidOperationException("Dokanti:AdminPassword must be 12–128 characters.");
            var admin = new Account { Username="admin",Role="Admin",ShopName="خوارزمي كود" }; admin.Hash=hasher.HashPassword(admin,pw); accounts.Add(admin); PersistAccounts();
            Console.WriteLine(generated ? $"FIRST RUN ONLY — admin password: {pw} (keep private; change after login)" : "FIRST RUN — admin account created from configured password.");
        }
    }
    static bool ValidPassword(string? p) => p is { Length: >=12 and <=128 };
    static string Normalize(string? u) => (u??"").Trim().ToLowerInvariant();
    static IResult Error(string msg,int code=400) => Results.Json(new {error=msg},statusCode:code);
    void Write<T>(string path,T value) { var tmp=path+".tmp"; File.WriteAllText(tmp,JsonSerializer.Serialize(value,json)); File.Move(tmp,path,true); }
    void PersistAccounts()=>Write(accountsPath,accounts);
    string ShopPath(Guid id)=>Path.Combine(shopDir,id.ToString("N")+".json");
    ShopData Load(Account a)=>JsonSerializer.Deserialize<ShopData>(File.ReadAllText(ShopPath(a.Id)),json)??throw new InvalidDataException("Invalid shop data");
    Account? Find(ClaimsPrincipal? p) => p?.Identity?.IsAuthenticated==true && Guid.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier),out var id) ? accounts.FirstOrDefault(a=>a.Id==id&&a.Enabled&&a.Stamp==p.FindFirstValue("stamp")&&a.Role==p.FindFirstValue(ClaimTypes.Role)) : null;
    public Account? Current(ClaimsPrincipal? p) { lock(gate) return Find(p); }
    public bool IsAdmin(ClaimsPrincipal p) { lock(gate) return Find(p)?.Role=="Admin"; }
    public Account? Authenticate(string? username,string? pw) { lock(gate) { var a=accounts.FirstOrDefault(x=>x.Username==Normalize(username)); if(a is null || !a.Enabled || pw is null || pw.Length>128 || hasher.VerifyHashedPassword(a,a.Hash,pw)==PasswordVerificationResult.Failed) return null; return a; } }
    public string? ChangePassword(ClaimsPrincipal p,PasswordRequest input) { lock(gate) { var a=Find(p); if(a is null)return "انتهت الجلسة"; if(!ValidPassword(input.NewPassword))return "كلمة المرور الجديدة من 12 إلى 128 حرفاً"; if(input.CurrentPassword is null||input.CurrentPassword.Length>128||hasher.VerifyHashedPassword(a,a.Hash,input.CurrentPassword)==PasswordVerificationResult.Failed)return "كلمة المرور الحالية غير صحيحة"; UpdatePassword(a,input.NewPassword!);return null; } }
    void UpdatePassword(Account a,string pw) { a.Hash=hasher.HashPassword(a,pw);a.Stamp=Guid.NewGuid().ToString("N");PersistAccounts(); }
    public object[] ListShops(){lock(gate)return accounts.Where(a=>a.Role=="Owner").OrderByDescending(a=>a.CreatedAt).Select(a=>a.Public(Load(a).State.GetProperty("shop").GetString())).ToArray();}
    public IResult CreateShop(CreateShopRequest input){lock(gate){var username=Normalize(input.Username);var name=(input.ShopName??"").Trim();if(name.Length is <1 or >150)return Error("أدخل اسم الدكان");if(!Regex.IsMatch(username,@"\A[a-z0-9][a-z0-9_.-]{2,49}\z"))return Error("اسم المستخدم 3–50 حرفاً إنجليزياً أو رقماً (يسمح . _ -)");if(!ValidPassword(input.Password))return Error("كلمة المرور من 12 إلى 128 حرفاً");if(accounts.Any(a=>a.Username==username))return Error("اسم المستخدم موجود",409);
        var a=new Account{Username=username,ShopName=name};a.Hash=hasher.HashPassword(a,input.Password!);
        var state=JsonSerializer.SerializeToElement(new {version=1,shop=name,branches=new[]{new{id=Guid.NewGuid(),name="الفرع الرئيسي"}},products=Array.Empty<object>(),sales=Array.Empty<object>(),purchases=Array.Empty<object>(),contacts=Array.Empty<object>(),debts=Array.Empty<object>(),expenses=Array.Empty<object>(),cash=Array.Empty<object>(),moves=Array.Empty<object>(),returns=Array.Empty<object>()},json);
        Write(ShopPath(a.Id),new ShopData{State=state});accounts.Add(a);try{PersistAccounts();}catch{accounts.Remove(a);throw;}return Results.Ok(a.Public());}}
    public IResult SetEnabled(Guid id,bool enabled){lock(gate){var a=accounts.FirstOrDefault(x=>x.Id==id&&x.Role=="Owner");if(a is null)return Error("الحساب غير موجود",404);a.Enabled=enabled;a.Stamp=Guid.NewGuid().ToString("N");PersistAccounts();return Results.Ok(a.Public());}}
    public IResult ResetPassword(Guid id,string? pw){lock(gate){var a=accounts.FirstOrDefault(x=>x.Id==id&&x.Role=="Owner");if(a is null)return Error("الحساب غير موجود",404);if(!ValidPassword(pw))return Error("كلمة المرور من 12 إلى 128 حرفاً");UpdatePassword(a,pw!);return Results.Ok();}}
    // Settings live in the server snapshot; only admins can change them.
    // Settings changes do not advance the financial revision, so an offline sale can still sync.
    static object Settings(ShopData d) => new { shop = d.State.GetProperty("shop"), branches = d.State.GetProperty("branches") };
    public IResult GetShopSettings(Guid id) { lock(gate) { var a=accounts.FirstOrDefault(x=>x.Id==id&&x.Role=="Owner"); return a is null ? Error("الحساب غير موجود",404) : Results.Ok(Settings(Load(a))); } }
    public IResult SetShopSettings(Guid id, ShopSettingsRequest input) { lock(gate) {
        var a=accounts.FirstOrDefault(x=>x.Id==id&&x.Role=="Owner"); if(a is null)return Error("الحساب غير موجود",404);
        var name=(input.ShopName??"").Trim(); var branch=(input.NewBranch??"").Trim();
        if(name.Length is <1 or >150 || branch.Length>150)return Error("أدخل اسماً صحيحاً");
        var data=Load(a); var state=JsonNode.Parse(data.State.GetRawText())!.AsObject(); var branches=state["branches"]!.AsArray();
        if(branch.Length>0) { if(branches.Any(x=>x!["name"]!.GetValue<string>()==branch))return Error("اسم الفرع موجود"); branches.Add(new JsonObject { ["id"]=Guid.NewGuid().ToString(), ["name"]=branch }); }
        state["shop"]=name; var next=JsonSerializer.SerializeToElement(state,json); if(!ValidState(next))return Error("بيانات غير صالحة");
        data.State=next; Write(ShopPath(a.Id),data); return Results.Ok(Settings(data));
    } }
    public IResult BackupShop(Guid id) { lock(gate) {
        var a=accounts.FirstOrDefault(x=>x.Id==id&&x.Role=="Owner"); if(a is null)return Error("الحساب غير موجود",404);
        var dir=Path.Combine(Path.GetDirectoryName(shopDir)!,"backups"); Directory.CreateDirectory(dir);
        var filename=a.Id.ToString("N")+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".json";
        File.Copy(ShopPath(a.Id),Path.Combine(dir,filename)); return Results.Ok(new { filename });
    } }
    static object Saved(ShopData d) => new { revision=d.Revision, settings=Settings(d) };
    public IResult GetState(ClaimsPrincipal p){lock(gate){var a=Find(p);if(a?.Role!="Owner")return Results.Unauthorized();return Results.Ok(Load(a));}}
    public IResult SaveState(ClaimsPrincipal p,SaveRequest input){lock(gate){var a=Find(p);if(a?.Role!="Owner")return Results.Unauthorized();var data=Load(a);if(input.OperationId==Guid.Empty)return Error("معرّف العملية غير صحيح");if(data.LastOperation==input.OperationId)return Results.Ok(Saved(data));if(data.Revision!=input.Revision)return Error("تعارض: توجد نسخة أحدث على الخادم. احفظ نسخة احتياطية قبل استبدال بياناتك.",409);if(input.State.ValueKind!=JsonValueKind.Object||input.State.GetRawText().Length>8_000_000)return Error("بيانات الدكان غير صالحة أو تتجاوز الحد المسموح");
        // Never trust client-supplied shop settings, including offline or older clients.
        JsonElement next; try { var state=JsonNode.Parse(input.State.GetRawText())!.AsObject(); state["shop"]=JsonNode.Parse(data.State.GetProperty("shop").GetRawText()); state["branches"]=JsonNode.Parse(data.State.GetProperty("branches").GetRawText()); next=JsonSerializer.SerializeToElement(state,json); }catch(JsonException){return Error("بيانات الدكان غير صالحة");}catch(ArgumentException){return Error("بيانات الدكان غير صالحة");}
        if(!ValidState(next))return Error("بيانات الدكان غير صالحة أو تتجاوز الحد المسموح");data.State=next;data.Revision++;data.LastOperation=input.OperationId;Write(ShopPath(a.Id),data);return Results.Ok(Saved(data));}}
    // Snapshot prototype: structural checks, not server-side accounting reconciliation.
    static bool ValidState(JsonElement root){try{if(root.ValueKind!=JsonValueKind.Object||root.GetRawText().Length>8_000_000||root.GetProperty("version").GetInt32()!=1||root.GetProperty("shop").GetString() is not {Length:>0 and <=150})return false;
        var branches=root.GetProperty("branches");if(branches.ValueKind!=JsonValueKind.Array||branches.GetArrayLength()==0)return false;
        var ids=new HashSet<Guid>();foreach(var b in branches.EnumerateArray()){if(!Guid.TryParse(b.GetProperty("id").GetString(),out var id)||!ids.Add(id)||b.GetProperty("name").GetString() is not {Length:>0 and <=150})return false;}
        foreach(var key in new[]{"products","sales","purchases","contacts","debts","expenses","cash","moves","returns"}){var arr=root.GetProperty(key);if(arr.ValueKind!=JsonValueKind.Array)return false;var seen=new HashSet<Guid>();foreach(var item in arr.EnumerateArray()){if(!Guid.TryParse(item.GetProperty("id").GetString(),out var id)||!seen.Add(id)||!Guid.TryParse(item.GetProperty("branch").GetString(),out var bid)||!ids.Contains(bid))return false;foreach(var prop in item.EnumerateObject()){if(prop.Name is "stock" or "quantity" or "cost" or "price" or "total" or "paid" or "amount" or "delta" && prop.Value.ValueKind!=JsonValueKind.Number)return false;}if(key=="sales"){foreach(var l in item.GetProperty("lines").EnumerateArray()){if(!Guid.TryParse(l.GetProperty("product").GetString(),out _)||l.GetProperty("quantity").ValueKind!=JsonValueKind.Number)return false;}}}}
        return true;}catch{return false;}}
}

using System;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

// OBS WebSocket v5. One outstanding request, no subscriptions, no remote host.
internal sealed class Obs : IDisposable
{
    readonly ClientWebSocket socket = new ClientWebSocket();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 262144, RecursionLimit = 32 };
    int sequence;
    public bool Live { get; private set; }
    public string Program { get; private set; }
    public string[] Scenes { get; private set; }
    const string Profile = "VRChat Screen Share";
    public bool Prepared { get; private set; }
    public string Session { get; private set; }

    static string Digest(string value)
    {
        using (var sha = SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }

    public async Task Connect(string password, int port)
    {
        socket.Options.Proxy = null;
        using (var deadline = new CancellationTokenSource(5000))
        {
            await socket.ConnectAsync(new Uri("ws://127.0.0.1:" + port), deadline.Token);
            Map hello = await Read(0, deadline.Token);
            if (!hello.ContainsKey("authentication") || string.IsNullOrEmpty(password))
                throw new InvalidOperationException("Enable OBS WebSocket password authentication.");
            Map auth = (Map)hello["authentication"];
            string proof = Digest(Digest(password + (string)auth["salt"]) + (string)auth["challenge"]);
            await Send(1, new { rpcVersion = 1, authentication = proof, eventSubscriptions = 0 }, deadline.Token);
            await Read(2, deadline.Token);
        }
        Map list = await Request("GetSceneList");
        Scenes = ((System.Collections.IEnumerable)list["scenes"]).Cast<Map>().Select(x => (string)x["sceneName"]).ToArray();
        await Refresh();
    }

    async Task Send(int op, object d, CancellationToken token)
    {
        byte[] data = Encoding.UTF8.GetBytes(json.Serialize(new { op, d }));
        await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, token);
    }

    async Task<Map> Read(int op, CancellationToken token)
    {
        var buffer = new byte[8192];
        using (var data = new MemoryStream())
        {
            while (true)
            {
                var part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (part.MessageType != WebSocketMessageType.Text || data.Length + part.Count > 262144)
                    throw new InvalidDataException();
                data.Write(buffer, 0, part.Count);
                if (part.EndOfMessage) break;
            }
            Map message = json.Deserialize<Map>(Encoding.UTF8.GetString(data.ToArray()));
            if ((int)message["op"] != op) throw new InvalidDataException();
            return (Map)message["d"];
        }
    }

    async Task<Map> Request(string requestType, object requestData = null)
    {
        string requestId = (++sequence).ToString();
        using (var deadline = new CancellationTokenSource(4500))
        {
            await Send(6, new { requestType, requestId, requestData = requestData ?? new {} }, deadline.Token);
            Map reply = await Read(7, deadline.Token);
            if ((string)reply["requestId"] != requestId || (string)reply["requestType"] != requestType)
                throw new InvalidDataException();
            if (!(bool)((Map)reply["requestStatus"])["result"])
                throw new InvalidOperationException("OBS declined " + requestType + ". Check OBS and your stream setup.");
            return reply.ContainsKey("responseData") ? (Map)reply["responseData"] : null;
        }
    }

    public async Task Refresh()
    {
        Map status = await Request("GetStreamStatus");
        bool wasLive = Live;
        Live = (bool)status["outputActive"] ||
            (status.ContainsKey("outputReconnecting") && (bool)status["outputReconnecting"]);
        if (wasLive && !Live) Session = null;
        Map scene = await Request("GetCurrentProgramScene");
        Program = (string)scene[scene.ContainsKey("sceneName") ? "sceneName" : "currentProgramSceneName"];
    }

    public async Task Select(string sceneName)
    {
        await Refresh();
        if (Live || !Scenes.Contains(sceneName)) throw new InvalidOperationException("Check OBS. Scene change blocked.");
        await RequireProfile();
        await Request("SetCurrentProgramScene", new { sceneName });
        await Refresh();
    }

    public async Task<string> AddDisplay(Display display)
    {
        await Refresh();
        if (Live || string.IsNullOrEmpty(display.Id))
            throw new InvalidOperationException("Stop streaming before adding a display.");
        await RequireProfile();
        Map video = await Request("GetVideoSettings");
        string sceneName = "Share " + display.Label.Replace("  /  ", " - ") + " " + Guid.NewGuid().ToString("N").Substring(0, 5);
        string inputName = sceneName + " capture";
        await Request("CreateScene", new { sceneName });
        Map item = await Request("CreateInput", new {
            sceneName, inputName, inputKind = "monitor_capture", sceneItemEnabled = false,
            inputSettings = new { monitor_id = display.Id, capture_cursor = true }
        });
        int sceneItemId = (int)item["sceneItemId"];
        Map choices = await Request("GetInputPropertiesListPropertyItems", new { inputName, propertyName = "monitor_id" });
        var monitors = ((System.Collections.IEnumerable)choices["propertyItems"]).Cast<Map>();
        if (!monitors.Any(x => (bool)x["itemEnabled"] && (string)x["itemValue"] == display.Id))
            throw new InvalidOperationException("OBS could not match this display. Set up Display Capture in OBS.");
        await Request("SetSceneItemTransform", new {
            sceneName, sceneItemId, sceneItemTransform = new {
                boundsType = "OBS_BOUNDS_SCALE_INNER", boundsWidth = video["baseWidth"], boundsHeight = video["baseHeight"],
                boundsAlignment = 0, alignment = 5, positionX = 0, positionY = 0
            }
        });
        await Refresh();
        if (Live) throw new InvalidOperationException("OBS started streaming. New display left disabled.");
        await RequireProfile();
        await Request("SetSceneItemEnabled", new { sceneName, sceneItemId, sceneItemEnabled = true });
        Scenes = Scenes.Concat(new[] {sceneName}).ToArray();
        return sceneName;
    }

    async Task RequireProfile()
    {
        if ((string)(await Request("GetProfileList"))["currentProfileName"] != Profile)
            throw new InvalidOperationException("Activate the VRChat Screen Share profile in OBS and reconnect.");
    }

    async Task Parameter(string parameterCategory, string parameterName, string parameterValue)
    {
        await RequireProfile();
        await Request("SetProfileParameter", new {parameterCategory, parameterName, parameterValue});
    }

    public async Task Prepare()
    {
        await Refresh();
        if (Live) throw new InvalidOperationException("Stop streaming before setting up the relay.");
        Map profiles = await Request("GetProfileList");
        if ((string)profiles["currentProfileName"] != Profile)
        {
            bool exists = ((System.Collections.IEnumerable)profiles["profiles"]).Cast<string>().Contains(Profile);
            await Request(exists ? "SetCurrentProfile" : "CreateProfile", new {profileName = Profile});
            await Task.Delay(750);
        }
        await Parameter("Output", "Mode", "Simple");
        await Parameter("SimpleOutput", "VBitrate", "1500");
        await Parameter("SimpleOutput", "ABitrate", "128");
        await Parameter("SimpleOutput", "StreamEncoder", "x264");
        await Refresh();
        Prepared = true;
    }

    public async Task Start(string confirmedScene)
    {
        await Refresh();
        if (!Prepared || Live || string.IsNullOrEmpty(confirmedScene) || confirmedScene != Program)
            throw new InvalidOperationException("OBS changed. Review the scene before starting.");
        string key = Relay.NewId();
        await RequireProfile();
        await Request("SetStreamServiceSettings", new {
            streamServiceType = "rtmp_custom",
            streamServiceSettings = new {server = Relay.Server, key, use_auth = false}
        });
        await Refresh();
        if (Live || confirmedScene != Program)
            throw new InvalidOperationException("OBS changed. Review the scene before starting.");
        await RequireProfile();
        await Request("StartStream");
        Session = key;
        await Refresh();
    }

    public async Task Stop()
    {
        await Request("StopStream");
        Session = null;
        await Refresh();
    }

    public void Dispose() { socket.Dispose(); }
}

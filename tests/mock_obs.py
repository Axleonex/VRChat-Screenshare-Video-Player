"""In-memory OBS protocol simulator. Never connects to the installed OBS instance."""
import asyncio
import base64
import hashlib
import json
import re

from websockets.asyncio.server import serve


def digest(text):
    return base64.b64encode(hashlib.sha256(text.encode()).digest()).decode()


async def main():
    actions = []

    async def simulate(ws):
        await ws.send(json.dumps({"op": 0, "d": {"rpcVersion": 1, "authentication": {
            "salt": "salt", "challenge": "challenge"}}}))
        hello = json.loads(await ws.recv())
        assert hello == {"op": 1, "d": {"rpcVersion": 1, "eventSubscriptions": 0,
                                       "authentication": digest(digest("test-onlysalt") + "challenge")}}
        await ws.send('{"op":2,"d":{"negotiatedRpcVersion":1}}')
        scene = "Away"
        live = False
        profile = "Personal"
        settings = {}
        monitor = None
        active = False
        async for raw in ws:
            packet = json.loads(raw)
            assert packet["op"] == 6
            req = packet["d"]
            name = req["requestType"]
            data = None
            if name == "GetSceneList":
                data = {"scenes": [{"sceneName": x} for x in ["Away", "Monitor"]]}
            elif name == "GetStreamStatus":
                data = {"outputActive": live}
            elif name == "GetCurrentProgramScene":
                data = {"sceneName": scene}
            elif name == "GetProfileList":
                data = {"profiles": [profile], "currentProfileName": profile}
                if actions[-1:] == ["StopStream"]:
                    await ws.send(json.dumps({"op": 7, "d": {"requestType": name,
                        "requestId": req["requestId"], "requestStatus": {"result": True, "code": 100}, "responseData": data}}))
                    await ws.wait_closed()
                    return
            elif name == "CreateProfile":
                profile = req["requestData"]["profileName"]
                assert profile == "VRChat Screen Share"
            elif name == "SetProfileParameter":
                assert profile == "VRChat Screen Share" and not live
                params = req["requestData"]
                settings[params["parameterName"]] = params["parameterValue"]
            elif name == "GetVideoSettings":
                data = {"baseWidth": 1920, "baseHeight": 1080}
            elif name == "CreateScene":
                assert not live
            elif name == "CreateInput":
                info = req["requestData"]
                assert not info["sceneItemEnabled"] and info["inputKind"] == "monitor_capture"
                monitor = info["inputSettings"]["monitor_id"]
                data = {"sceneItemId": 7}
            elif name == "GetInputPropertiesListPropertyItems":
                data = {"propertyItems": [{"itemValue": "device1", "itemEnabled": True}]}
            elif name == "SetSceneItemTransform":
                assert monitor == "device1" and req["requestData"]["sceneItemTransform"]["boundsWidth"] == 1920
            elif name == "SetSceneItemEnabled":
                assert monitor == "device1" and req["requestData"]["sceneItemId"] == 7
                active = req["requestData"]["sceneItemEnabled"]
            elif name == "SetStreamServiceSettings":
                assert profile == "VRChat Screen Share" and active and not live
                assert settings == {"VBitrate": "1500", "ABitrate": "128", "Mode": "Simple", "StreamEncoder": "x264"}
                service = req["requestData"]["streamServiceSettings"]
                assert service["server"] == "rtmp://topaz.chat/live" and not service["use_auth"]
                assert re.fullmatch(r"vrc[a-f0-9]{32}", service["key"])
                actions.append(name)
            else:
                actions.append(name)
                if name == "SetCurrentProgramScene":
                    assert not live
                    scene = req["requestData"]["sceneName"]
                elif name == "StartStream":
                    assert not live and scene == "Monitor"
                    live = True
                elif name == "StopStream":
                    assert live
                    live = False
                    profile = "Personal"
                else:
                    raise AssertionError(name)
            result = {"requestType": name, "requestId": req["requestId"],
                      "requestStatus": {"result": True, "code": 100}}
            if data is not None:
                result["responseData"] = data
            await ws.send(json.dumps({"op": 7, "d": result}))

    async with serve(simulate, "127.0.0.1", 0) as server:
        proc = await asyncio.create_subprocess_exec(
            "build/standalone/Tests.exe", str(server.sockets[0].getsockname()[1]))
        try:
            result = await asyncio.wait_for(proc.wait(), 25)
        finally:
            if proc.returncode is None:
                proc.kill()
                await proc.wait()
        if result:
            raise RuntimeError("companion process failed")
    assert actions == ["SetCurrentProgramScene", "SetStreamServiceSettings", "StartStream", "StopStream"]


asyncio.run(main())

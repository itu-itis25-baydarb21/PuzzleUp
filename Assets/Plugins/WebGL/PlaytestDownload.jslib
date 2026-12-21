// Lets a WebGL build hand the playtest log to the participant as a file they can send back.
// On a phone the share sheet opens (WhatsApp, Mail, ...), since a downloaded file is hard to attach
// there; on a computer, or where sharing files is not supported, the file is downloaded.
mergeInto(LibraryManager.library, {
    PlaytestDownload: function (namePtr, textPtr) {
        var name = UTF8ToString(namePtr);
        var text = UTF8ToString(textPtr);

        function download() {
            var blob = new Blob([text], { type: "text/plain;charset=utf-8" });
            var link = document.createElement("a");
            link.href = URL.createObjectURL(blob);
            link.download = name;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            setTimeout(function () { URL.revokeObjectURL(link.href); }, 1000);
        }

        var touch = window.matchMedia && window.matchMedia("(pointer: coarse)").matches;
        var file = null;
        try { file = new File([text], name, { type: "text/plain" }); } catch (e) { file = null; }

        if (touch && file && navigator.canShare && navigator.canShare({ files: [file] })) {
            navigator.share({ files: [file], title: "Puzzle Up! playtest", text: name })
                .catch(function (error) {
                    // A participant who closes the share sheet can press the button again;
                    // anything else (no permission, no share target) falls back to a download
                    if (!error || error.name !== "AbortError") download();
                });
            return;
        }
        download();
    },

    // Posts the answers to a Google Form, as its own page would. The form's reply cannot be read from
    // another site (no-cors), so only a network failure is noticed; that is tried again a few times.
    PlaytestSubmit: function (urlPtr, fieldPtr, textPtr) {
        var url = UTF8ToString(urlPtr);
        var field = UTF8ToString(fieldPtr);
        var text = UTF8ToString(textPtr);

        function send(triesLeft) {
            var body = new URLSearchParams();
            body.append(field, text);
            fetch(url, { method: "POST", mode: "no-cors", body: body, keepalive: text.length < 60000 })
                .catch(function () {
                    if (triesLeft > 0) setTimeout(function () { send(triesLeft - 1); }, 4000);
                });
        }
        send(3);
    },

    PlaytestIsTouchDevice: function () {
        return (window.matchMedia && window.matchMedia("(pointer: coarse)").matches) ? 1 : 0;
    }
});

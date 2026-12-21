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

    PlaytestIsTouchDevice: function () {
        return (window.matchMedia && window.matchMedia("(pointer: coarse)").matches) ? 1 : 0;
    }
});

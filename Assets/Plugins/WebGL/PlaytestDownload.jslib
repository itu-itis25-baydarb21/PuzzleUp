// Lets a WebGL build hand the playtest log to the participant as a file they can send back
mergeInto(LibraryManager.library, {
    PlaytestDownload: function (namePtr, textPtr) {
        var name = UTF8ToString(namePtr);
        var text = UTF8ToString(textPtr);
        var blob = new Blob([text], { type: "text/csv;charset=utf-8" });
        var link = document.createElement("a");
        link.href = URL.createObjectURL(blob);
        link.download = name;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        setTimeout(function () { URL.revokeObjectURL(link.href); }, 1000);
    }
});

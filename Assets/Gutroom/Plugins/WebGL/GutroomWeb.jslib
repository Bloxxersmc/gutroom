mergeInto(LibraryManager.library, {
  // Speak a line with the browser's speech synthesis. Prefers the neural "Natural" voices Edge ships.
  GutroomSpeak: function (textPtr, male, seed, pitch, rate, volume, urgent) {
    var text = UTF8ToString(textPtr);
    var ss = window.speechSynthesis;
    if (!ss) return;
    var voices = ss.getVoices();
    var en = [];
    for (var i = 0; i < voices.length; i++) if (/^en/i.test(voices[i].lang)) en.push(voices[i]);
    var want = male ? /(guy|davis|andrew|brian|christopher|eric|roger|steffan|tony|jason|ryan|thomas|william|david|mark|daniel|alex|fred|george|male)/i
                    : /(aria|jenny|ava|emma|michelle|ana|sara|nancy|jane|libby|sonia|natasha|clara|zira|hazel|susan|samantha|karen|moira|female)/i;
    var natural = [], plain = [];
    for (var j = 0; j < en.length; j++) {
      if (!want.test(en[j].name)) continue;
      if (/natural|neural|online/i.test(en[j].name)) natural.push(en[j]); else plain.push(en[j]);
    }
    var pool = natural.length ? natural : plain.length ? plain : en;
    var u = new SpeechSynthesisUtterance(text);
    if (pool.length) u.voice = pool[seed % pool.length];
    u.pitch = Math.max(0, Math.min(2, pitch));
    u.rate = Math.max(0.5, Math.min(2, rate));
    u.volume = Math.max(0, Math.min(1, volume));
    if (urgent) ss.cancel();
    ss.speak(u);
  },
  GutroomStopSpeech: function () { if (window.speechSynthesis) window.speechSynthesis.cancel(); },
  GutroomPageArg: function (namePtr) {
    var name = UTF8ToString(namePtr);
    var v = new URLSearchParams(window.location.search).get(name) || "";
    var n = lengthBytesUTF8(v) + 1;
    var p = _malloc(n);
    stringToUTF8(v, p, n);
    return p;
  }
});

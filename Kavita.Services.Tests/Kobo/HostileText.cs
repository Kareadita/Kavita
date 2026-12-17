namespace Kavita.Services.Tests.Kobo;

/// <summary>
/// Text a title, name or tag can hold once it comes from a file name, ComicInfo, Kavita+ or a user edit
/// </summary>
public static class HostileText
{
    public static readonly (string Name, string Text)[] Cases =
    [
        ("full width", "Ｎｅｗ　Ｘ－Ｍｅｎ　＃１２　Ｖｏｌ．２"),
        ("full width digits", "第１２巻"),
        ("half width katakana", "ﾜﾝﾋﾟｰｽ ｶﾞｲﾄﾞ"),
        ("emoji with joiners", "👨‍👩‍👧‍👦 Family 🇯🇵 🏳️‍🌈"),
        ("combining marks", "Pokémon Ƶ̵̡̢̛̗̘̙̜̝̞̟̠̊̋̌̍̎̏̐̑̒̓"),
        ("right to left", "مرحبا بالعالم שלום"),
        ("bidi override", "‮gnp.exe‬ Evil"),
        ("zero width", "Zero​Width‍⁠﻿Join"),
        ("xml specials", "<b>Tom & Jerry</b> \"quoted\" 'single' ]]> <!-- -->"),
        ("format braces", "Issue {0} {1} {{2}} {"),
        ("tabs and newlines", "Line one\r\nLine two\tTabbed"),
        ("control characters", "Bell\u0007 Escape\u001B Unit\u001F"),
        ("null character", "Null\0Char"),
        ("lone high surrogate", "Broken \uD800 surrogate"),
        ("lone low surrogate", "Broken \uDC00 surrogate"),
        ("noncharacters", "Non￾￿char"),
        ("private use", "Private  use"),
        ("whitespace only", "   　 "),
        ("very long", new string('Ｗ', 5000)),
    ];

    public static TheoryData<int> Indexes()
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < Cases.Length; i++)
        {
            data.Add(i);
        }

        return data;
    }
}

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Kavita.Common.Extensions;
using Kavita.Models.Constants;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.Font;

namespace Kavita.Services.Scanner;

public static partial class Parser
{
    // NOTE: If you change this, don't forget to change in the UI (see Series Detail)
    public const string DefaultChapter = ParserConstants.DefaultChapter;
    public const string LooseLeafVolume = ParserConstants.LooseLeafVolume;
    public const int DefaultChapterNumber = ParserConstants.DefaultChapterNumber;
    public const int LooseLeafVolumeNumber = ParserConstants.LooseLeafVolumeNumber;
    /// <summary>
    /// The Volume Number of Specials to reside in
    /// </summary>
    public const int SpecialVolumeNumber = ParserConstants.SpecialVolumeNumber;
    public const string SpecialVolume = ParserConstants.SpecialVolume;

    public const int RegexTimeoutMs = 500;
    public static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(RegexTimeoutMs);

    public const string ImageFileExtensions = @"(\.png|\.jpeg|\.jpg|\.webp|\.gif|\.avif)"; // Don't forget to update CoverChooser
    public const string ArchiveFileExtensions = @"\.cbz|\.zip|\.rar|\.cbr|\.tar.gz|\.7zip|\.7z|\.cb7|\.cbt";
    public const string EpubFileExtension = @"\.epub";
    public const string PdfFileExtension = @"\.pdf";
    private const string BookFileExtensions = EpubFileExtension + "|" + PdfFileExtension;
    private const string XmlRegexExtensions = @"\.xml";
    public const string MacOsMetadataFileStartsWith = @"._";
    public const string FontFileExtensions = @"\.[woff2|ttf|otf|woff]";

    public const string SupportedExtensions =
        ArchiveFileExtensions + "|" + ImageFileExtensions + "|" + BookFileExtensions;

    private const RegexOptions MatchOptions =
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly ImmutableArray<string> FormatTagSpecialKeywords = ImmutableArray.Create(
        "Special", "Reference", "Director's Cut", "Box Set", "Box-Set", "Annual", "Anthology", "Epilogue",
        "One Shot", "One-Shot", "Prologue", "TPB", "Trade Paper Back", "Omnibus", "Compendium", "Absolute", "Graphic Novel",
        "GN", "FCBD", "Giant Size");

    private static readonly char[] LeadingZeroesTrimChars = ['0'];

    private static readonly char[] SpacesAndSeparators = ['\0', '\t', '\r', ' ', '-', ','];


    private const string Number = @"\d+(\.\d)?";
    private const string NumberRange = Number + @"(-" + Number + @")?";
    // #19, #-1, #19.5, #19.HU, #5AU, #PR-10, #½, #∞, #X. The dotted suffix skips a trailing file extension, so #04.cbz stays 04.
    // A suffix without a dot needs 2+ letters, so variant covers like #1A stay with #1
    private const string IssueNumber =
        @"(?:\d*½|∞|-?(?:[a-z]+-)?\d+(?:\.\d+|(?!(?:" + SupportedExtensions + @")$)\.[a-z]+|[a-z]{2,})?|[a-z]+(?![a-z\d]))";

    /// <summary>
    /// non-greedy matching of a string where parenthesis are balanced
    /// </summary>
    public const string BalancedParen = @"(?:[^()]|(?<open>\()|(?<-open>\)))*?(?(open)(?!))";
    /// <summary>
    /// non-greedy matching of a string where square brackets are balanced
    /// </summary>
    public const string BalancedBracket = @"(?:[^\[\]]|(?<open>\[)|(?<-open>\]))*?(?(open)(?!))";
    /// <summary>
    /// Matches [Complete], release tags like [kmts] but not [ Complete ] or [kmts ]
    /// </summary>
    private const string TagsInBrackets = $@"\[(?!\s){BalancedBracket}(?<!\s)\]";


    /// <summary>
    /// Matches against font-family css syntax. Does not match if url import has data: starting, as that is binary data
    /// </summary>
    /// <remarks>See here for some examples https://developer.mozilla.org/en-US/docs/Web/CSS/@font-face</remarks>
    public static readonly Regex FontSrcUrlRegex = new(@"(?<Start>(?:src:\s?)?(?:url|local)\((?!data:)" + "(?:[\"']?)" + @"(?!data:))"
                                                       + "(?<Filename>(?!data:)[^\"']+?)" + "(?<End>[\"']?" + @"\);?)",
        MatchOptions, RegexTimeout);
    /// <summary>
    /// https://developer.mozilla.org/en-US/docs/Web/CSS/@import
    /// </summary>
    public static readonly Regex CssImportUrlRegex = new("(@import\\s([\"|']|url\\([\"|']))(?<Filename>[^'\"]+)([\"|']\\)?);",
        MatchOptions | RegexOptions.Multiline, RegexTimeout);
    /// <summary>
    /// Misc css image references, like background-image: url(), border-image, or list-style-image
    /// </summary>
    /// Original prepend: (background|border|list-style)-image:\s?)?
    public static readonly Regex CssImageUrlRegex = new(@"(url\((?!data:).(?!data:))" + "(?<Filename>(?!data:)[^\"']*)" + @"(.\))",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// An Appropriate guess at an ASIN being valid
    /// </summary>
    public static readonly Regex AsinRegex = new(@"^(B0|BT)[0-9A-Z]{8}$",
        MatchOptions, RegexTimeout);

    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")]
    public static partial Regex CamelCaseRegex();
    [GeneratedRegex(@"[^a-zA-Z0-9]")]
    public static partial Regex NonAlphanumericRegex();

    private static readonly Regex ImageRegex = new($"^{ImageFileExtensions}$",
        MatchOptions, RegexTimeout);
    private static readonly Regex ArchiveFileRegex = new(ArchiveFileExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex ComicInfoArchiveRegex = new(@"\.cbz|\.cbr|\.cb7|\.cbt",
        MatchOptions, RegexTimeout);
    private static readonly Regex XmlRegex = new(XmlRegexExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex BookFileRegex = new(BookFileExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex CoverImageRegex = new(@"(?<!back[\s_-])(?<!\(back )(?<!back)(?:^|[^a-zA-Z0-9])(!?cover|folder)(?![a-zA-Z0-9]|s\b)",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// Supports Batman (2020) or Batman (2)
    /// </summary>
    private static readonly Regex SeriesAndYearRegex = new(@"^\D+\s\((?<Year>\d+)\)$",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// Recognizes the Special token only
    /// </summary>
    private static readonly Regex SpecialTokenRegex = new(@"SP\d+",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// An additional check to avoid situations like "One Piece - Vol 4 ch 2 - vol 6 omakes"
    /// </summary>
    private static readonly Regex DuplicateVolumeRegex = new Regex(
        @"(?i)(vol\.?|volume|v)(\s|_)*\d+.*?(vol\.?|volume|v)(\s|_)*\d+",
        MatchOptions, RegexTimeout);

    private static readonly Regex DuplicateChapterRegex = new Regex(
        @"(?i)(ch\.?|chapter|c)(\s|_)*\d+.*?(ch\.?|chapter|c)(\s|_)*\d+",
        MatchOptions, RegexTimeout);

    // Regex to detect range patterns that should NOT be treated as duplicates (History's Strongest c1-c4)
    private static readonly Regex VolumeRangeRegex = new Regex(
        @"(vol\.?|v)(\s|_)?\d+(\.\d+)?-(vol\.?|v)(\s|_)?\d+(\.\d+)?",
        MatchOptions, RegexTimeout);

    private static readonly Regex ChapterRangeRegex = new Regex(
        @"(ch\.?|c)(\s|_)?\d+(\.\d+)?-(ch\.?|c)(\s|_)?\d+(\.\d+)?",
        MatchOptions, RegexTimeout);

    // Regex to find volume number after a volume marker
    private static readonly Regex VolumeNumberRegex = new Regex(
        @"(vol\.?|volume|v)(\s|_)*(?<Volume>\d+(\.\d+)?(-\d+(\.\d+)?)?)",
        MatchOptions, RegexTimeout);

    // Regex to find chapter number after a chapter marker
    private static readonly Regex ChapterNumberRegex = new Regex(
        @"(ch\.?|chapter|c)(\s|_)*(?<Chapter>\d+(\.\d+)?(-\d+(\.\d+)?)?)",
        MatchOptions, RegexTimeout);



    [GeneratedRegex(@"(\((완결?|完)\)|\[(완결?|完)\])", MatchOptions,  RegexTimeoutMs)]
    private static partial Regex HasEndMarkerRegex();

    private static readonly Regex[] MangaSeriesRegex =
    [
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(?<Series>.+?)(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"(?<Series>.+?)Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(?<Series>.+?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?<Series>.+?)(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(?<Series>.+?)(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Grand Blue Dreaming - SP02
        new Regex(
            @"(?<Series>.*)(\b|_|-|\s)(?:sp)\d",
            MatchOptions, RegexTimeout),
        // Mad Chimera World - Volume 005 - Chapter 026.cbz (couldn't figure out how to get Volume negative lookaround working on below regex),
        // The Duke of Death and His Black Maid - Vol. 04 Ch. 054.5 - V4 Omake
        new Regex(
            @"(?<Series>.+?)(\s|_|-)+(?:Vol(ume|\.)?(\s|_|-)+\d+)(\s|_|-)+(?:(Ch|Chapter|Ch)\.?)(\s|_|-)+(?<Chapter>\d+)",
            MatchOptions,
            RegexTimeout),
        // [SugoiSugoi]_NEEDLESS_Vol.2_-_Disk_The_Informant_5_[ENG].rar, Yuusha Ga Shinda! - Vol.tbd Chapter 27.001 V2 Infection ①.cbz,
        // Nagasarete Airantou - Vol. 30 Ch. 187.5 - Vol.30 Omake
        new Regex(
            @"^(?<Series>.+?)(?:\s*|_|\-\s*)+(?:Ch(?:apter|\.|)\s*\d+(?:\.\d+)?(?:\s*|_|\-\s*)+)?Vol(?:ume|\.|)\s*(?:\d+|tbd)(?:\s|_|\-\s*).+",
            MatchOptions, RegexTimeout),
        // Ichiban_Ushiro_no_Daimaou_v04_ch34_[VISCANS].zip, VanDread-v01-c01.zip
        new Regex(
            @"(?<Series>.*)(\b|_)v(?<Volume>\d+-?\d*)(\s|_|-)",
            MatchOptions,
            RegexTimeout),
        // Gokukoku no Brynhildr - c001-008 (v01) [TrinityBAKumA], Black Bullet - v4 c17 [batoto]
        new Regex(
            @"(?<Series>.+?)( - )(?:v|vo|c|chapters|tome|t|ch)\d",
            MatchOptions, RegexTimeout),
        // Kedouin Makoto - Corpse Party Musume, Chapter 19 [Dametrans].zip
        new Regex(
            @"(?<Series>.*)(?:, Chapter )(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Please Go Home, Akutsu-San! - Chapter 038.5 - Volume Announcement.cbz, My Charms Are Wasted on Kuroiwa Medaka - Ch. 37.5 - Volume Extras
        new Regex(
            @"(?<Series>.+?)(\s|_|-)(?!Vol)(\s|_|-)((?:Chapter)|(?:Ch\.))(\s|_|-)(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // [dmntsf.net] One Piece - Digital Colored Comics Vol. 20 Ch. 177 - 30 Million vs 81 Million.cbz
        new Regex(
            @"(?<Series>.+?):? (\b|_|-)(vol|tome)\.?(\s|-|_)?\d+",
            MatchOptions, RegexTimeout),
        // [xPearse] Kyochuu Rettou Chapter 001 Volume 1 [English] [Manga] [Volume Scans]
        new Regex(
            @"(?<Series>.+?):?(\s|\b|_|-)Chapter(\s|\b|_|-)\d+(\s|\b|_|-)(vol)(ume)",
            MatchOptions,
            RegexTimeout),
        // Kyochuu Rettou T3, Kyochuu Rettou - Tome 3
        new Regex(
            @"(?<Series>.+?):? (\b|_|-)(t\d+|tome(\b|_)\d+)",
            MatchOptions,
            RegexTimeout),
        // [xPearse] Kyochuu Rettou Volume 1 [English] [Manga] [Volume Scans]
        new Regex(
            @"(?<Series>.+?):? (\b|_|-)(vol)(ume)",
            MatchOptions,
            RegexTimeout),
        //Knights of Sidonia c000 (S2 LE BD Omake - BLAME!) [Habanero Scans]
        new Regex(
            @"(?<Series>.*?)(?<!\()\bc\d+\b",
            MatchOptions, RegexTimeout),
        //Tonikaku Cawaii [Volume 11], Darling in the FranXX - Volume 01.cbz
        new Regex(
            @"(?<Series>.*)(?: _|-|\[|\()\s?(vol(ume)?|tome|t\d+)",
            MatchOptions, RegexTimeout),
        // Momo The Blood Taker - Chapter 027 Violent Emotion.cbz, Grand Blue Dreaming - SP02 Extra (2019) (Digital) (danke-Empire).cbz
        new Regex(
            @"^(?<Series>(?!Vol).+?)(?:(ch(apter|\.)(\b|_|-|\s))|sp)\d",
            MatchOptions, RegexTimeout),
        // Historys Strongest Disciple Kenichi_v11_c90-98.zip, Killing Bites Vol. 0001 Ch. 0001 - Galactica Scanlations (gb)
        new Regex(
            @"(?<Series>.*) (\b|_|-)(v|ch\.?|c|s)\d+",
            MatchOptions, RegexTimeout),
        // Hinowa ga CRUSH! 018 (2019) (Digital) (LuCaZ).cbz
        new Regex(
            @"(?<Series>.*)\s+(?<Chapter>\d+)\s+(?:\(\d{4}\))\s",
            MatchOptions, RegexTimeout),
        // Goblin Slayer - Brand New Day 006.5 (2019) (Digital) (danke-Empire)
        new Regex(
            @"(?<Series>.*) (-)?(?<Chapter>\d+(?:.\d+|-\d+)?) \(\d{4}\)",
            MatchOptions, RegexTimeout),
        // Noblesse - Episode 429 (74 Pages).7z
        new Regex(
            @"(?<Series>.*)(\s|_)(?:Episode|Ep\.?)(\s|_)(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Kodoja #001 (March 2016), Ladies Top 100 - #1, Ladies Top 100 - #1 (2016) (Digital)
        // A # marks the chapter explicitly, so a trailing number before it belongs to the series (Ladies Top 100).
        // Must stay below the Vol/Chapter marker regexes above (Monster #8 Ch. 001) and above the (year) regex below, to make sure all test cases still work :)
        new Regex(
            @"^(?!Vol)(?!Chapter)(?<Series>.*)(\s|_|-)+#\d+",
            MatchOptions, RegexTimeout),
        // Akame ga KILL! ZERO (2016-2019) (Digital) (LuCaZ)
        new Regex(
            @"(?<Series>.*)\(\d",
            MatchOptions, RegexTimeout),
        // Tonikaku Kawaii (Ch 59-67) (Ongoing)
        new Regex(
            @"(?<Series>.*)(\s|_)\((c\s|ch\s|chapter\s)",
            MatchOptions, RegexTimeout),
        // Fullmetal Alchemist chapters 101-108
        new Regex(
            @"(?<Series>.+?)(\s|_|\-)+?chapters(\s|_|\-)+?\d+(\s|_|\-)+?",
            MatchOptions, RegexTimeout),
        // It's Witching Time! 001 (Digital) (Anonymous1234)
        new Regex(
            @"(?<Series>.+?)(\s|_|\-)+?\d+(\s|_|\-)\(",
            MatchOptions, RegexTimeout),
        //Ichinensei_ni_Nacchattara_v01_ch01_[Taruby]_v1.1.zip must be before [Suihei Kiki]_Kasumi_Otoko_no_Ko_[Taruby]_v1.1.zip
        // due to duplicate version identifiers in file.
        new Regex(
            @"(?<Series>.*)(v|s)\d+(-\d+)?(_|\s)",
            MatchOptions, RegexTimeout),
        //[Suihei Kiki]_Kasumi_Otoko_no_Ko_[Taruby]_v1.1.zip
        new Regex(
            @"(?<Series>.*)(v|s)\d+(-\d+)?",
            MatchOptions, RegexTimeout),
        // Black Bullet (This is very loose, keep towards bottom)
        new Regex(
            @"(?<Series>.*)(_)(v|vo|c|volume)( |_)\d+",
            MatchOptions, RegexTimeout),
        // [Hidoi]_Amaenaideyo_MS_vol01_chp02.rar
        new Regex(
            @"(?<Series>.*)( |_)(vol\d+)?( |_)(?:Chp\.? ?\d+)",
            MatchOptions, RegexTimeout),
        // Mahoutsukai to Deshi no Futekisetsu na Kankei Chp. 1
        new Regex(
            @"(?<Series>.*)( |_)(?:Chp.? ?\d+)",
            MatchOptions, RegexTimeout),
        // Corpse Party -The Anthology- Sachikos game of love Hysteric Birthday 2U Chapter 01
        new Regex(
            @"^(?!Vol)(?<Series>.*)( |_)Chapter( |_)(\d+)",
            MatchOptions, RegexTimeout),

        // Fullmetal Alchemist chapters 101-108.cbz
        new Regex(
            @"^(?!vol)(?<Series>.*)( |_)(chapters( |_)?)\d+-?\d*",
            MatchOptions, RegexTimeout),
        // Umineko no Naku Koro ni - Episode 1 - Legend of the Golden Witch #1
        new Regex(
            @"^(?!Vol\.?)(?<Series>.*)( |_|-)(?<!-)(episode|chapter|(ch\.?) ?)\d+-?\d*",
            MatchOptions, RegexTimeout),
        // Baketeriya ch01-05.zip
        new Regex(
            @"^(?!Vol)(?<Series>.*)ch\d+-?\d?",
            MatchOptions, RegexTimeout),
        // Magi - Ch.252-005.cbz
        new Regex(
            @"(?<Series>.*)( ?- ?)Ch\.\d+-?\d*",
            MatchOptions, RegexTimeout),
        // Korean catch all for symbols 죠시라쿠! 2년 후 1권
        new Regex(
            @"^(?!Vol)(?!Chapter)(?<Series>.+?)(-|_|\s|#)\d+(-\d+)?(권|화|話)",
            MatchOptions, RegexTimeout),
        // Series Title Max 100- #1 (#4836), Kodoja #001 (March 2016)
        new Regex(
            @"^(?!Vol)(?!Chapter)(?<Series>.+?)(\s|_)*-?\s*#\d+",
            MatchOptions, RegexTimeout),
        // [BAA]_Darker_than_Black_Omake-1, Bleach 001-002, Kodoja #001 (March 2016), Episode 20.cbz (no match), 24-7 Magical Maiden Mimi - 01
        new Regex(
            @"^(?!Vol)(?!Chapter)(?!(Ch(ap)?|Ep(isode)?)\.?\s*\d)(?<Series>(?>(?:\d+-\d+\s)?).+?)(-|_|\s|#)\d+(-\d+)?",
            MatchOptions, RegexTimeout),
        // Baketeriya ch01-05.zip, Akiiro Bousou Biyori - 01.jpg, Beelzebub_172_RHS.zip, Cynthia the Mission 29.rar, A Compendium of Ghosts - 031 - The Third Story_ Part 12 (Digital) (Cobalt001), Ch. 45.cbz (no match), 24-7 Magical Maiden Mimi - 01
        new Regex(
            @"^(?!Vol\.?)(?!Chapter)(?!(Ch(ap)?|Ep(isode)?)\.?\s*\d)(?<Series>(?>(?:\d+-\d+\s)?).+?)(\s|_|-)(?<!-)(ch|chapter)?\.?\d+-?\d*",
            MatchOptions, RegexTimeout),
        // [BAA]_Darker_than_Black_c1 (This is very greedy, make sure it's close to last)
        new Regex(
            @"^(?!Vol)(?<Series>.*)( |_|-)(ch?)\d+",
            MatchOptions, RegexTimeout),
        // Japanese Volume: n巻 -> Volume n
        new Regex(
            @"(?<Series>.+?)第(?<Volume>\d+(?:(\-)\d+)?)巻",
            MatchOptions, RegexTimeout)

    ];

    private static readonly Regex[] ComicSeriesRegex =
    [
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(?<Series>.+?)(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"(?<Series>.+?)Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(?<Series>.+?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?<Series>.+?)(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(?<Series>.+?)(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Tintin - T22 Vol 714 pour Sydney
        new Regex(
            @"(?<Series>.+?)\s?(\b|_|-)\s?((vol|tome|t)\.?)(?<Volume>\d+(-\d+)?)",
            MatchOptions, RegexTimeout),
        // Invincible Vol 01 Family matters (2005) (Digital), Mob Psycho 100 Volume 1
        new Regex(
            @"(?<Series>.+?)(\b|_)((vol(ume)?|tome|t)\.?)(\s|_)(?<Volume>\d+(-\d+)?)",
            MatchOptions, RegexTimeout),
        // Batman Beyond 2.0 001 (2013)
        new Regex(
            @"^(?<Series>.+?\S\.\d) (?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // 04 - Asterix the Gladiator (1964) (Digital-Empire) (WebP by Doc MaKS)
        new Regex(
            @"^(?<Volume>\d+)\s(-\s|_)(?<Series>.*(\d{4})?)( |_)(\(|\d+)",
            MatchOptions, RegexTimeout),
        // 01 Spider-Man & Wolverine 01.cbr
        new Regex(
            @"^(?<Volume>\d+)\s(?:-\s)(?<Series>.*) (\d+)?",
            MatchOptions, RegexTimeout),
        // Batman & Wildcat (1 of 3)
        new Regex(
            @"(?<Series>.*(\d{4})?)( |_)(?:\((?<Volume>\d+) of \d+)",
            MatchOptions, RegexTimeout),
        // Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus), Aldebaran-Antares-t6
        new Regex(
            @"^(?<Series>.+?)(?: |_|-)(v|t)\d+",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics chapter 25, Mob Psycho 100 Ch 1
        new Regex(
            @"^(?<Series>.+?)(?: |_)ch(apter)?\.? ?\d+",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics issue #25, Amazing Man Comics issue #-1
        new Regex(
            @"^(?<Series>.+?)(?: |_)i(ssue) #-?\d+",
            MatchOptions, RegexTimeout),
        // Batman Wayne Family Adventures - Ep. 001 - Moving In
        new Regex(
            @"^(?<Series>.+?)(\s|_|-)(?:Ep\.?)(\s|_|-)+\d+",
            MatchOptions, RegexTimeout),
        // Batgirl Vol.2000 #57 (December, 2004)
        new Regex(
            @"^(?<Series>.+?)Vol\.?\s?#?(?:\d+)",
            MatchOptions, RegexTimeout),
        // Batman & Robin the Teen Wonder #0, The Incredible Hulk #-1 (1997), Book and Record Set #PR-10 (1974)
        new Regex(
            @"^(?<Series>.*)(?: |_)#" + IssueNumber,
            MatchOptions, RegexTimeout),
        // Batman & Catwoman - Trail of the Gun 01, Batman & Grendel (1996) 01 - Devil's Bones, Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?: \d+)",
            MatchOptions, RegexTimeout),
        // Scott Pilgrim 02 - Scott Pilgrim vs. The World (2005)
        new Regex(
            @"^(?<Series>.+?)(?: |_)(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // The First Asterix Frieze (WebP by Doc MaKS)
        new Regex(
            @"^(?<Series>.*)(?: |_)(?!\(\d{4}|\d{4}-\d{2}\))\(",
            MatchOptions, RegexTimeout),
        // spawn-123, spawn-chapter-123 (from https://github.com/Girbons/comics-downloader)
        new Regex(
            @"^(?<Series>.+?)-(chapter-)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // MUST BE LAST: Batman & Daredevil - King of New York
        new Regex(
            @"^(?<Series>.*)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] MangaVolumeRegex =
    [
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Dance in the Vampire Bund v16-17, Dance in the Vampire Bund Tome 1
        new Regex(
            @"(?<Series>.*)(\b|_)(v|tome(\s|_)?|t)(?<Volume>\d+-?\d+)(\s|_)",
            MatchOptions, RegexTimeout),
        // Nagasarete Airantou - Vol. 30 Ch. 187.5 - Vol.31 Omake, On Mars - Volume #1
        new Regex(
            @"^(?<Series>.+?)(\s*Chapter\s*\d+)?(\s|_|\-\s)+((Vol(ume)?|tome)\.?(\s|_)?#?)(?<Volume>\d+(\.\d+)?(\-\d+(\.\d+)?)?)(.+?|$)",
            MatchOptions, RegexTimeout),
        // Historys Strongest Disciple Kenichi_v11_c90-98.zip or Dance in the Vampire Bund v16-17
        new Regex(
            @"(?<Series>.*)(\b|_)(?!\[)v(?<Volume>" + NumberRange + @")(?!\])(\b|_)",
            MatchOptions, RegexTimeout),
        // Kodomo no Jikan vol. 10, [dmntsf.net] One Piece - Digital Colored Comics Vol. 20.5-21.5 Ch. 177
        new Regex(
            @"(?<Series>.*)(\b|_)(vol\.? ?)(?<Volume>\d+(\.\d)?(-\d+)?(\.\d)?)",
            MatchOptions, RegexTimeout),
        // Killing Bites Vol. 0001 Ch. 0001 - Galactica Scanlations (gb)
        new Regex(
            @"(vol\.? ?#?)(?<Volume>\d+(\.\d)?)",
            MatchOptions, RegexTimeout),
        // Tonikaku Cawaii [Volume 11].cbz, Volume #1.cbz
        new Regex(
            @"((volume|tome)\s#?)(?<Volume>\d+(\.\d)?)",
            MatchOptions, RegexTimeout),
            // Tower Of God S01 014 (CBT) (digital).cbz, Tower Of God T01 014 (CBT) (digital).cbz,
        new Regex(
            @"(?<Series>.*)(\b|_)((S|T)(?<Volume>\d+)(\b|_))",
            MatchOptions, RegexTimeout),
        // vol_001-1.cbz for MangaPy default naming convention
        new Regex(
            @"(vol_)(?<Volume>\d+(\.\d)?)",
            MatchOptions, RegexTimeout),

        // Chinese Volume: 第n卷 -> Volume n, 第n册 -> Volume n, 幽游白书完全版 第03卷 天下 or 阿衰online 第1册
        new Regex(
            @"第(?<Volume>\d+)(卷|册)",
            MatchOptions, RegexTimeout),
        // Chinese Volume: 卷n -> Volume n, 册n -> Volume n
        new Regex(
            @"(卷|册)(?<Volume>\d+)",
            MatchOptions, RegexTimeout),
        // Korean Volume: 제n회|장 -> Volume n, n권|장 -> Volume n, 63권#200.zip -> Volume 63 (no chapter, #200 is just files inside)
        new Regex(
            @"제?(?<Volume>\d+(\.\d+)?)(권|장)",
            MatchOptions, RegexTimeout),
        // Korean Season: 시즌n -> Season n,
        new Regex(
            @"시즌(?<Volume>\d+(\-\d+)?)",
            MatchOptions, RegexTimeout),
        // Korean Season: 시즌n -> Season n, n시즌 -> season n
        new Regex(
            @"(?<Volume>\d+(\-|~)?\d+?)시즌",
            MatchOptions, RegexTimeout),
        // Korean Season: 시즌n -> Season n, n시즌 -> season n
        new Regex(
            @"시즌(?<Volume>\d+(\-|~)?\d+?)",
            MatchOptions, RegexTimeout),
        // Japanese Volume: n巻 -> Volume n
        new Regex(
            @"(?<Volume>\d+(?:(\-)\d+)?)巻",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] ComicVolumeRegex =
    [
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?: |_)(t|v)(?<Volume>" + NumberRange + @")",
            MatchOptions, RegexTimeout),
        // Batgirl Vol.2000 #57 (December, 2004)
        new Regex(
            @"^(?<Series>.+?)(?:\s|_)(v|vol|volume|tome|t)\.?(\s|_)?(?<Volume>" + NumberRange + @")",
            MatchOptions, RegexTimeout),
        // Chinese Volume: 第n卷 -> Volume n, 第n册 -> Volume n, 幽游白书完全版 第03卷 天下 or 阿衰online 第1册
        new Regex(
            @"第(?<Volume>\d+)(卷|册)",
            MatchOptions, RegexTimeout),
        // Chinese Volume: 卷n -> Volume n, 册n -> Volume n
        new Regex(
            @"(卷|册)(?<Volume>\d+)",
            MatchOptions, RegexTimeout),
        // Korean Volume: 제n권 -> Volume n, n권  -> Volume n, 63권#200.zip
        new Regex(
            @"제?(?<Volume>\d+)권",
            MatchOptions, RegexTimeout),
        // Japanese Volume: n巻 -> Volume n
        new Regex(
            @"(?<Volume>\d+(?:(\-)\d+)?)巻",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] ComicChapterRegex =
    [
        // Thai Volume: บทที่ n -> Chapter n, ตอนที่ n -> Chapter n
        new Regex(
            @"(บทที่|ตอนที่)(\s)?(\.?)(\s|_)?(?<Chapter>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Batman & Wildcat (1 of 3)
        new Regex(
            @"(?<Series>.*(\d{4})?)( |_)(?:\((?<Chapter>\d+) of \d+)",
            MatchOptions, RegexTimeout),
        // Batman Beyond 04 (of 6) (1999). Skips "#-1 (of 3)", so the # rule below keeps the sign
        new Regex(
            @"(?<Series>.+?)(?<!#-)(?<Chapter>\d+)(\s|_|-)?\(of",
            MatchOptions, RegexTimeout),
        // Batman Beyond 2.0 001 (2013)
        new Regex(
            @"^(?<Series>.+?\S\.\d) (?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?: |_)v(?<Volume>\d+)(?: |_)(c? ?)(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)(c? ?)",
            MatchOptions, RegexTimeout),
        // Batman & Robin the Teen Wonder #0, The Incredible Hulk #-1 (1997), The Amazing Spider-Man #19.HU (2019)
        new Regex(
            @"^(?<Series>.+?)(?:\s|_)#(?<Chapter>" + IssueNumber + ")",
            MatchOptions, RegexTimeout),
        // Batman 2016 - Chapter 01, Batman 2016 - Issue 01, Batman 2016 - Issue #01, Blade Runner 2019 - Ch. 01
        new Regex(
            @"^(?<Series>.+?)((chapter|ch|c)\.?|issue)(_|\s)#?(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)",
            MatchOptions, RegexTimeout),
        // Invincible 070.5 - Invincible Returns 1 (2010) (digital) (Minutemen-InnerDemons).cbr
        new Regex(
            @"^(?<Series>.+?)(?<!Vol)(?<!Vol.)(?<!Volume)(?<!Tome)(?:\s|_)(c? ?(chapter)?)(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))(c? ?)-",
            MatchOptions, RegexTimeout),
        // Batgirl Vol.2000 #57 (December, 2004)
        new Regex(
            @"^(?<Series>.+?)(?:vol\.?\d+)\s#(?<Chapter>\d+)",
            MatchOptions,
            RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Batman & Catwoman - Trail of the Gun 01, Batman & Grendel (1996) 01 - Devil's Bones, Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?<!Vol)(?<!Vol.)(?<!Volume)(?<!Tome)(?: (?<Chapter>\d+))(?!\d)(?![\s_]*-?[\s_]*(?:(?:vol(?:ume)?|tome)(?![a-zA-Z])|v\d))(?!.*\b(?:vol(?:ume)?|tome)\.?\s*\d)",
            MatchOptions, RegexTimeout),
        // Saga 001 (2012) (Digital) (Empire-Zone)
        new Regex(
            @"(?<Series>.+?)(?: |_)(c? ?)(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)\s\(\d{4}",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics chapter 25
        new Regex(
            @"^(?!Vol)(?<Series>.+?)( |_)c(hapter)( |_)(?<Chapter>\d*)",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics issue #25
        new Regex(
            @"^(?!Vol)(?<Series>.+?)( |_)i(ssue)( |_) #(?<Chapter>\d*)",
            MatchOptions, RegexTimeout),
        // spawn-123, spawn-chapter-123 (from https://github.com/Girbons/comics-downloader), W0rldtr33-001, Carthago Vol 1-5 (no match)
        new Regex(
            @"^(?<Series>.+?)(?<!\b(?:v|vol|volume|tome|t)\.?[\s_]?\d+)-(chapter-)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
    ];

    private static readonly Regex[] ImageChapterRegex =
    [
        // #1, # 10, #10.5, #1 Noir Edition. From #3410 (/Series/#1/002.jpg)
        new Regex(
            @"^\s*#\s*(?<Chapter>\d+(?:\.\d+)?)",
            MatchOptions, RegexTimeout),
    ];

    private static readonly Regex[] MangaChapterRegex =
    [
        // Thai Chapter: บทที่ n -> Chapter n, ตอนที่ n -> Chapter n, เล่ม n -> Volume n, เล่มที่ n -> Volume n
        new Regex(
            @"(?<Volume>((เล่ม|เล่มที่))?(\s|_)?\.?\d+)(\s|_)(บทที่|ตอนที่)\.?(\s|_)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Historys Strongest Disciple Kenichi_v11_c90-98.zip, ...c90.5-100.5
        // Trailing (?(Range)|(?![a-zA-Z])) keeps this from matching inside ripper/scanlator tags like "(c1fi7)"
        // (a bare short number glued to more letters) while still allowing ranges like c001-006x1.
        new Regex(
            @"(\b|_)(c|ch)(\.?\s?)(?<Chapter>(?>\d+(\.\d)?)(?<Range>-c?\d+(\.\d)?)?)(?(Range)|(?:x\d+)?(?![a-zA-Z]))",
            MatchOptions, RegexTimeout),
        // [Suihei Kiki]_Kasumi_Otoko_no_Ko_[Taruby]_v1.1.zip
        new Regex(
            @"v\d+\.(\s|_)(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Umineko no Naku Koro ni - Episode 3 - Banquet of the Golden Witch #02.cbz (Rare case, if causes issue remove), On Mars - Volume #1 (no match)
        new Regex(
            @"^(?<Series>.*)(?<!Vol(ume)?\.?)(?: |_)#(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Green Worldz - Chapter 027, Kimi no Koto ga Daidaidaidaidaisuki na 100-nin no Kanojo Chapter 11-10
        new Regex(
            @"^(?!Vol)(?<Series>.*)\s?(?<!vol\. )\sChapter\s(?<Chapter>\d+(?:\.?[\d-]+)?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Chinese Chapter: 第n话 -> Chapter n, 【TFO汉化&Petit汉化】迷你偶像漫画第25话
        new Regex(
            @"第(?<Chapter>\d+)话",
            MatchOptions, RegexTimeout),
        // Korean Chapter: 제n화 -> Chapter n, 가디언즈 오브 갤럭시 죽음의 보석.E0008.7화#44
        new Regex(
            @"제?(?<Chapter>\d+(?:\.\d+)?)(?:-\d+)?(회|화|장)",
            MatchOptions, RegexTimeout),
        // Korean Chapter: 第10話 -> Chapter n, [ハレム]ナナとカオル ～高校生のSMごっこ～　第1話
        new Regex(
            @"第?(?<Chapter>\d+(?:\.\d+|-\d+)?)話",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Fullmetal Alchemist chapters 101-108
        new Regex(
            @"^(?<Series>.+?)\schapter(?:s)?\s(?<Chapter>\d+-\d+)",
            MatchOptions, RegexTimeout),
        // Hinowa ga CRUSH! 018 (2019) (Digital) (LuCaZ).cbz, Hinowa ga CRUSH! 018.5 (2019) (Digital) (LuCaZ).cbz, Soulmate - 01. Time Travel
        new Regex(
            @"^(?<Series>.+?)(?<!Vol)(?<!Vol.)(?<!Volume)(?<!Tome)\s(\d\s)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(?!\d|\.\d|권)(?:\s\(\d{4}\))?(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))(?!.*\bv\.?\d)(?!.*\b(?:vol(?:ume)?|tome)\.?\s*\d)(?<!\bv\.?\d.*)(?<!\b(?:vol(?:ume)?|tome)\.?\s*\d.*)(\b|_|-)",
            MatchOptions, RegexTimeout),
        // Tower Of God S01 014 (CBT) (digital).cbz
        new Regex(
            @"(?<Series>.*)\sS(?<Volume>\d+)\s(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Beelzebub_01_[Noodles].zip, Beelzebub_153b_RHS.zip
        new Regex(
            @"^((?!v|vo|vol|Volume).)*(\s|_)(?<Chapter>\.?\d+(?:.\d+|-\d+)?)(?<Part>b)?(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))(?!.*\bv\.?\d)(?!.*\b(?:vol(?:ume)?|tome)\.?\s*\d)(\s|_|\[|\()",
            MatchOptions, RegexTimeout),
        // Yumekui-Merry_DKThias_Chapter21.zip
        new Regex(
            @"Chapter(?<Chapter>\d+(-\d+)?)", //(?:.\d+|-\d+)?
            MatchOptions, RegexTimeout),
        // [Hidoi]_Amaenaideyo_MS_vol01_chp02.rar
        new Regex(
            @"(?<Series>.*)(\s|_)(vol\d+)?(\s|_)Chp\.? ?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Vol 1 Chapter 2
        new Regex(
            @"(?<Volume>((vol|volume|v))?(\s|_)?\.?\d+)(\s|_)(Chp|Chapter)\.?(\s|_)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
    ];

    private static readonly Regex MangaEditionRegex = new Regex(
        // Tenjo Tenge {Full Contact Edition} v01 (2011) (Digital) (ASTC).cbz
        // To Love Ru v01 Uncensored (Ch.001-007)
        @"\b(?:Omnibus(?:\s?Edition)?|Uncensored)\b",
        MatchOptions, RegexTimeout
    );

    // Matches anything between balanced parenthesis, tags between brackets, {} and {Complete}
    private static readonly Regex CleanupRegex = new Regex(
        $@"(?:\({BalancedParen}\)|{TagsInBrackets}|\{{\}}|\{{Complete\}})",
        MatchOptions, RegexTimeout
    );

    // Don't strip parens for cases like rent-a-(really shy)-girlfriend
    private static readonly Regex GluedParenRegex = new Regex(
        $@"(?<=[a-z0-9]-?)\({BalancedParen}\)(?=-?[a-z0-9])",
        MatchOptions, RegexTimeout
    );

    // If SP\d+ is in the filename, we force treat it as a special regardless if volume or chapter might have been found.
    private static readonly Regex SpecialMarkerRegex = new Regex(
        @"SP\d+",
        MatchOptions, RegexTimeout
    );

    private static readonly Regex EmptySpaceRegex = new Regex(
        @"\s{2,}",
        MatchOptions, RegexTimeout
    );

    /// <summary>
    /// ComicTagger pattern for ComicInfo.Notes field
    /// </summary>
    /// <remarks>Scraped metadata from ComicVine [CVDB734524]</remarks>
    private static readonly Regex ComicVineScrapperRegex =  new Regex(
        @"ComicVine\s\[CVDB(?<Id>\d+)\]",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// Metron pattern for ComicInfo.Notes field
    /// </summary>
    /// <remarks>Tagged with MetronTagger-4.4.0 using info from Metron on 2025-12-24 12:32:18. [issue_id:156409]</remarks>
    private static readonly Regex MetronScrapperRegex =  new Regex(
        @"MetronTagger-.*\[issue_id:(?<Id>\d+)\]",
        MatchOptions, RegexTimeout);



    public static MangaFormat ParseFormat(string filePath)
    {
        if (IsArchive(filePath)) return MangaFormat.Archive;
        if (IsImage(filePath)) return MangaFormat.Image;
        if (IsEpub(filePath)) return MangaFormat.Epub;
        if (IsPdf(filePath)) return MangaFormat.Pdf;
        return MangaFormat.Unknown;
    }

    public static string ParseEdition(string filePath)
    {
        filePath = ReplaceUnderscores(filePath);
        var match = MangaEditionRegex.Match(filePath);
        return match.Success ? match.Value : string.Empty;
    }

    /// <summary>
    /// If the file has SP marker.
    /// </summary>
    /// <param name="filePath"></param>
    /// <returns></returns>
    public static bool HasSpecialMarker(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return false;
        return SpecialMarkerRegex.IsMatch(filePath);
    }

    public static int ParseSpecialIndex(string filePath)
    {
        var match = SpecialMarkerRegex.Match(filePath).Value.Replace("SP", string.Empty);
        if (string.IsNullOrEmpty(match)) return 0;
        return int.Parse(match);
    }

    public static bool IsSpecial(string? filePath, LibraryType type)
    {
        return HasSpecialMarker(filePath);
    }

    private static string ParseMangaSeries(string filename)
    {
        foreach (var regex in MangaSeriesRegex)
        {
            var matches = regex.Matches(filename);
            var group = matches
                .Select(match => match.Groups["Series"])
                .FirstOrDefault(group => group.Success && group != Match.Empty);

            if (group != null)
            {
                return CleanTitle(group.Value);
            }
        }

        return string.Empty;
    }
    public static string ParseComicSeries(string filename)
    {
        foreach (var regex in ComicSeriesRegex)
        {
            var matches = regex.Matches(filename);
            var group = matches
                .Select(match => match.Groups["Series"])
                .FirstOrDefault(group => group.Success && group != Match.Empty);
            if (group != null) return CleanTitle(group.Value, true);
        }

        return string.Empty;
    }

    public static string ParseMangaVolume(string filename)
    {
        filename = RemoveDuplicateVolumeIfExists(filename);

        foreach (var regex in MangaVolumeRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var group in matches.Select(match => match.Groups))
            {
                if (!group["Volume"].Success || group["Volume"] == Match.Empty) continue;

                var value = group["Volume"].Value;
                var hasPart = group["Part"].Success;
                return FormatValue(value, hasPart);
            }
        }

        return LooseLeafVolume;
    }

    public static string ParseComicVolume(string filename)
    {
        foreach (var regex in ComicVolumeRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var group in matches.Select(match => match.Groups))
            {
                if (!group["Volume"].Success || group["Volume"] == Match.Empty) continue;

                var value = group["Volume"].Value;
                var hasPart = group["Part"].Success;
                return FormatValue(value, hasPart);
            }
        }

        return LooseLeafVolume;
    }


    private static string FormatValue(string value, bool hasPart)
    {
        if (value.StartsWith('-'))
        {
            return $"-{FormatValue(value[1..], hasPart)}";
        }

        if (!value.Contains('-'))
        {
            var trimmed = RemoveLeadingZeroes(hasPart ? AddChapterPart(value) : value);

            var startedWithNumber = value.Length > 0 && char.IsDigit(value[0]);
            var numberWasRemoved = char.IsLetter(trimmed[0]);
            if (startedWithNumber && numberWasRemoved)
            {
                // "0AU" trims to "AU": the zero is the issue number, not padding
                return "0" + trimmed;
            }

            return trimmed;
        }

        var tokens = value.Split("-");
        var from = RemoveLeadingZeroes(tokens[0]);

        if (tokens.Length != 2) return from;

        // Occasionally users will use c01-c02 instead of c01-02, clean any leftover c
        if (tokens[1].StartsWith("c", StringComparison.InvariantCultureIgnoreCase))
        {
            tokens[1] = tokens[1].Replace("c", string.Empty, StringComparison.InvariantCultureIgnoreCase);
        }
        var to = RemoveLeadingZeroes(hasPart ? AddChapterPart(tokens[1]) : tokens[1]);
        return $"{from}-{to}";
    }

    public static string ParseSeries(string filename, LibraryType type)
    {
        return type switch
        {
            LibraryType.Manga => ParseMangaSeries(filename),
            LibraryType.Comic => ParseComicSeries(filename),
            LibraryType.Book => ParseMangaSeries(filename),
            LibraryType.Image => ParseMangaSeries(filename),
            LibraryType.LightNovel => ParseMangaSeries(filename),
            LibraryType.ComicVine => ParseComicSeries(filename),
            _ => string.Empty
        };
    }

    public static string ParseVolume(string filename, LibraryType type)
    {
        return type switch
        {
            LibraryType.Manga => ParseMangaVolume(filename),
            LibraryType.Comic => ParseComicVolume(filename),
            LibraryType.Book => ParseMangaVolume(filename),
            LibraryType.Image => ParseImageVolume(filename),
            LibraryType.LightNovel => ParseMangaVolume(filename),
            LibraryType.ComicVine => ParseComicVolume(filename),
            _ => LooseLeafVolume
        };
    }

    public static string ParseChapter(string filename, LibraryType type)
    {
        return type switch
        {
            LibraryType.Manga => ParseMangaChapter(filename),
            LibraryType.Comic => ParseComicChapter(filename),
            LibraryType.Book => ParseMangaChapter(filename),
            LibraryType.Image => ParseImageChapter(filename),
            LibraryType.LightNovel => ParseMangaChapter(filename),
            LibraryType.ComicVine => ParseComicChapter(filename),
            _ => DefaultChapter
        };
    }

    /// <summary>
    /// <see cref="ParseMangaVolume"/> then the number of a Season folder if it returns <see cref="LooseLeafVolume"/>
    /// </summary>
    private static string ParseImageVolume(string filename)
    {
        var volume = ParseMangaVolume(filename);
        if (!IsLooseLeafVolume(volume)) return volume;

        var season = SeasonFolderRegex().Match(filename);
        return season.Success ? FormatValue(season.Groups["Volume"].Value, false) : LooseLeafVolume;
    }

    /// <summary>
    /// <see cref="ParseMangaChapter"/> then <see cref="ImageChapterRegex"/> if it returns <see cref="DefaultChapter"/>
    /// </summary>
    private static string ParseImageChapter(string filename)
    {
        var chapter = ParseMangaChapter(filename);
        if (!IsDefaultChapter(chapter)) return chapter;

        foreach (var regex in ImageChapterRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var groups in matches.Select(match => match.Groups))
            {
                if (!groups["Chapter"].Success || groups["Chapter"] == Match.Empty) continue;

                return FormatValue(groups["Chapter"].Value, groups["Part"].Success);
            }
        }

        return DefaultChapter;
    }

    private static string ParseMangaChapter(string filename)
    {
        filename = RemoveDuplicateChapterIfExists(filename);

        foreach (var regex in MangaChapterRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var groups in matches.Select(match => match.Groups))
            {
                if (!groups["Chapter"].Success || groups["Chapter"] == Match.Empty) continue;

                var value = groups["Chapter"].Value;
                var hasPart = groups["Part"].Success;

                return FormatValue(value, hasPart);
            }
        }

        return DefaultChapter;
    }

    private static string AddChapterPart(string value)
    {
        if (value.Contains('.'))
        {
            return value;
        }

        return $"{value}.5";
    }

    private static string ParseComicChapter(string filename)
    {
        foreach (var regex in ComicChapterRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var groups in matches.Select(match => match.Groups))
            {
                if (!groups["Chapter"].Success || groups["Chapter"] == Match.Empty) continue;
                var value = ExpandHalf(groups["Chapter"].Value);
                var hasPart = groups["Part"].Success;
                return FormatValue(value, hasPart);

            }
        }

        return DefaultChapter;
    }

    /// <summary>
    /// ½ -> 0.5, 1½ -> 1.5. Anything else is returned unchanged
    /// </summary>
    public static string ExpandHalf(string value)
    {
        if (!value.EndsWith('½')) return value;

        var whole = value[..^1];
        return $"{(whole.Length == 0 ? "0" : whole)}.5";
    }

    private static string RemoveEditionTagHolders(string title)
    {
        title = CleanupRegex.Replace(title, m =>
        {
            var glued = GluedParenRegex.Match(title, m.Index);
            return glued.Success && glued.Index == m.Index ? m.Value : string.Empty;
        });

        title = MangaEditionRegex.Replace(title, string.Empty);

        return title;
    }


    /// <summary>
    /// Translates _ -> spaces, trims front and back of string, removes release groups
    /// <example>
    /// Hippos_the_Great [Digital], -> Hippos the Great
    /// </example>
    /// </summary>
    /// <param name="title"></param>
    /// <param name="isComic"></param>
    /// <returns></returns>

    public static string CleanTitle(string title, bool isComic = false)
    {

        title = ReplaceUnderscores(title);

        title = RemoveEditionTagHolders(title);

        title = title.Trim(SpacesAndSeparators);

        title = EmptySpaceRegex.Replace(title, " ");

        return title;
    }


    /// <summary>
    /// Pads the start of a number string with 0's so ordering works fine if there are over 100 items.
    /// Handles ranges (ie 4-8) -> (004-008).
    /// </summary>
    /// <param name="number"></param>
    /// <returns>A zero padded number</returns>
    public static string PadZeros(string number)
    {
        if (!number.Contains('-')) return PerformPadding(number);

        var tokens = number.Split("-");
        return $"{PerformPadding(tokens[0])}-{PerformPadding(tokens[1])}";
    }

    private static string PerformPadding(string number)
    {
        var num = int.Parse(number);
        return num switch
        {
            < 10 => "00" + num,
            < 100 => "0" + num,
            _ => number
        };
    }

    public static string RemoveLeadingZeroes(string title)
    {
        var ret = title.TrimStart(LeadingZeroesTrimChars);
        if (string.IsNullOrEmpty(ret)) return "0";

        return ret.StartsWith('.') ? $"0{ret}" : ret;
    }

    public static bool IsArchive(string filePath)
    {
        return ArchiveFileRegex.IsMatch(Path.GetExtension(filePath));
    }
    public static bool IsComicInfoExtension(string filePath)
    {
        return ComicInfoArchiveRegex.IsMatch(Path.GetExtension(filePath));
    }
    public static bool IsBook(string filePath)
    {
        return BookFileRegex.IsMatch(Path.GetExtension(filePath));
    }

    public static bool IsImage(string filePath)
    {
        return !filePath.StartsWith('.') && ImageRegex.IsMatch(Path.GetExtension(filePath));
    }

    public static bool IsXml(string filePath)
    {
        return XmlRegex.IsMatch(Path.GetExtension(filePath));
    }

    public static bool IsRange(string range)
    {
        return !string.IsNullOrEmpty(range) && Regex.IsMatch(range, @"^[\d\-.]+$", MatchOptions, RegexTimeout);
    }

    public static float MinNumberFromRange(string range)
    {
        try
        {
            // Check if the range string is not null or empty
            if (string.IsNullOrEmpty(range) || !Regex.IsMatch(range, @"^[\d\-.]+$", MatchOptions, RegexTimeout))
            {
                return 0.0f;
            }

            // Check if there is a range or not
            if (!NumberRangeRegex().IsMatch(range)) return range.AsFloat();

            var tokens = range.Replace("_", string.Empty).Split("-", StringSplitOptions.RemoveEmptyEntries);
            return tokens.Min(t => t.AsFloat());
        }
        catch (Exception)
        {
            return 0.0f;
        }
    }


    public static float MaxNumberFromRange(string range)
    {
        try
        {
            // Check if the range string is not null or empty
            if (string.IsNullOrEmpty(range) || !Regex.IsMatch(range, @"^[\d\-.]+$", MatchOptions, RegexTimeout))
            {
                return 0.0f;
            }

            // Check if there is a range or not
            if (!NumberRangeRegex().IsMatch(range)) return range.AsFloat();

            var tokens = range.Replace("_", string.Empty).Split("-", StringSplitOptions.RemoveEmptyEntries);
            return tokens.Max(t => t.AsFloat());

        }
        catch (Exception)
        {
            return 0.0f;
        }
    }

    public static string Normalize(string name)
    {
        return name.ToNormalized();
    }

    /// <summary>
    /// Responsible for preparing special title for rendering to the UI. Replaces _ with ' ' and strips out SP\d+
    /// </summary>
    /// <param name="name"></param>
    /// <returns>Always returns a non-null string</returns>
    public static string CleanSpecialTitle(string? name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        var cleaned = SpecialTokenRegex.Replace(name.Replace('_', ' '), string.Empty).Trim();

        return string.IsNullOrEmpty(cleaned) ? name : cleaned;
    }


    /// <summary>
    /// Tests whether the file is a cover image such that: contains "cover", is named "folder", and is an image
    /// </summary>
    /// <remarks>If the path has "backcover" in it, it will be ignored</remarks>
    /// <param name="filename">Filename with extension</param>
    /// <returns></returns>
    public static bool IsCoverImage(string filename)
    {
        return IsImage(filename) && CoverImageRegex.IsMatch(filename);
    }

    /// <summary>
    /// Cover images are skipped by the parsers and never become a file of the series, except in Image libraries
    /// </summary>
    /// <param name="filename">Filename with extension</param>
    /// <param name="type">Library type</param>
    public static bool IsSkippedCoverImage(string filename, LibraryType type)
    {
        return type != LibraryType.Image && IsCoverImage(filename);
    }

    // Synology reports @eaDir in several casings (@eadir, @eaDIR)
    private static readonly HashSet<string> ExcludedFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // Synology
        "@eaDir", "#recycle", "#snapshot",
        // QNAP
        "@Recycle", "@Recently-Snapshot", ".@__thumb", ".qpkg",
        // Samba vfs_recycle default repository (TrueNAS, OpenMediaVault)
        ".recycle",
        // ZFS and snapper snapshots hold a full copy of the library each
        ".zfs", ".snapshots",
        // Windows
        "$RECYCLE.BIN", "System Volume Information",
        // macOS
        "__MACOSX", ".Trashes", ".Spotlight-V100", ".fseventsd", ".TemporaryItems", ".DocumentRevisions-V100", ".AppleDouble",
        // Linux
        "lost+found", ".Trash",
        // Syncthing
        ".stversions", ".stfolder",
        // WD My Cloud
        ".wdmc",
        // Readers
        ".caltrash", ".yacreaderlibrary",
    };

    /// <summary>
    /// A NAS, OS, sync or reader folder that never holds library files
    /// </summary>
    public static bool IsExcludedFolderName(string name)
    {
        return ExcludedFolderNames.Contains(name)
               || name.StartsWith(MacOsMetadataFileStartsWith, StringComparison.Ordinal)
               || name.StartsWith(".Trash-", StringComparison.OrdinalIgnoreCase);
    }


    public static bool HasBlacklistedFolderInPath(string path)
    {
        return path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(IsExcludedFolderName);
    }


    public static bool IsEpub(string filePath)
    {
        return Path.GetExtension(filePath).Equals(".epub", StringComparison.InvariantCultureIgnoreCase);
    }

    public static bool IsPdf(string filePath)
    {
        return Path.GetExtension(filePath).Equals(".pdf", StringComparison.InvariantCultureIgnoreCase);
    }

    /// <summary>
    /// Cleans an author's name
    /// </summary>
    /// <remarks>If the author is Last, First, this will not reverse</remarks>
    /// <param name="author"></param>
    /// <returns></returns>
    public static string CleanAuthor(string author)
    {
        return string.IsNullOrEmpty(author) ? string.Empty : author.Trim();
    }

    /// <summary>
    /// Cleans user query string input
    /// </summary>
    /// <param name="query"></param>
    /// <returns></returns>
    public static string CleanQuery(string query)
    {
        return Uri.UnescapeDataString(query).Trim().Replace(@"%", string.Empty)
            .Replace(":", string.Empty);
    }

    /// <summary>
    /// Normalizes the slashes in a path to be <see cref="Path.AltDirectorySeparatorChar"/>
    /// </summary>
    /// <example>/manga/1\1 -> /manga/1/1</example>
    /// <param name="path"></param>
    /// <returns></returns>
    public static string NormalizePath(string? path)
    {
        return path.NormalizePath();
    }

    /// <summary>
    /// Checks against a set of strings to validate if a ComicInfo.Format should receive special treatment
    /// </summary>
    /// <param name="comicInfoFormat"></param>
    /// <returns></returns>
    public static bool HasComicInfoSpecial(string comicInfoFormat)
    {
        return FormatTagSpecialKeywords.Contains(comicInfoFormat);
    }

    /// <summary>
    /// Detects if there is an End Marker in the filename
    /// </summary>
    /// <param name="filename"></param>
    /// <returns></returns>
    public static bool HasEndMarker(string filename)
    {
        return HasEndMarkerRegex().IsMatch(filename);
    }

    private static string ReplaceUnderscores(string name)
    {
        return string.IsNullOrEmpty(name) ? string.Empty : name.Replace('_', ' ');
    }

    /// <summary>
    /// If the name matches exactly Series (Volume digits)
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    public static bool IsSeriesAndYear(string? name)
    {
        return !string.IsNullOrEmpty(name) && SeriesAndYearRegex.IsMatch(name);
    }

    /// <summary>
    /// Parse a Year from a Comic Series: Series Name (YEAR)
    /// </summary>
    /// <example>Harley Quinn (2024) returns 2024</example>
    /// <param name="name"></param>
    /// <returns></returns>
    public static string ParseYear(string? name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        var match = SeriesAndYearRegex.Match(name);
        if (!match.Success) return string.Empty;

        return match.Groups["Year"].Value;
    }

    [return: NotNullIfNotNull(nameof(filename))]
    public static string? RemoveExtensionIfSupported(string? filename)
    {
        if (string.IsNullOrEmpty(filename)) return filename;

        if (SupportedExtensionsRegex().IsMatch(filename))
        {
            return SupportedExtensionsRegex().Replace(filename, string.Empty);
        }
        return filename;
    }

    /// <summary>
    /// Checks for a duplicate volume marker and removes it
    /// </summary>
    /// <param name="filename"></param>
    /// <returns></returns>
    private static string RemoveDuplicateVolumeIfExists(string filename)
    {
        // First check if this contains a volume range pattern - if so, don't process as duplicate (v1-v2, edge case)
        if (VolumeRangeRegex.IsMatch(filename))
            return filename;

        var duplicateMatch = DuplicateVolumeRegex.Match(filename);
        if (!duplicateMatch.Success) return filename;

        // Find the start position of the first volume marker
        var firstVolumeStart = duplicateMatch.Groups[1].Index;

        // Find the volume number after the first marker
        var volumeNumberMatch = VolumeNumberRegex.Match(filename, firstVolumeStart);
        if (!volumeNumberMatch.Success) return filename;

        var volumeNumberEnd = volumeNumberMatch.Index + volumeNumberMatch.Length;

        // Find the second volume marker after the first volume number
        var secondVolumeMatch = VolumeNumberRegex.Match(filename, volumeNumberEnd);
        if (secondVolumeMatch.Success)
        {
            // Truncate the filename at the second volume marker
            return filename.Substring(0, secondVolumeMatch.Index).TrimEnd(' ', '-', '_');
        }

        return filename;
    }

    /**
     * Replaced non-alphanumerical chars with a space
     */
    public static string PrettifyFileName(string name)
    {
        return NonAlphanumericRegex().Replace(name, " ").Replace("VariableFont", "Variable Font");
    }

    /// <summary>
    /// Removes duplicate chapter markers from filename, keeping only the first occurrence
    /// </summary>
    /// <param name="filename">Original filename</param>
    /// <returns>Processed filename with duplicate chapter markers removed</returns>
    public static string RemoveDuplicateChapterIfExists(string filename)
    {
        // First check if this contains a chapter range pattern - if so, don't process as duplicate (c1-c2, edge case)
        if (ChapterRangeRegex.IsMatch(filename))
            return filename;

        var duplicateMatch = DuplicateChapterRegex.Match(filename);
        if (!duplicateMatch.Success) return filename;

        // Find the start position of the first chapter marker
        var firstChapterStart = duplicateMatch.Groups[1].Index;

        // Find the chapter number after the first marker
        var chapterNumberMatch = ChapterNumberRegex.Match(filename, firstChapterStart);
        if (!chapterNumberMatch.Success) return filename;

        var chapterNumberEnd = chapterNumberMatch.Index + chapterNumberMatch.Length;

        // Find the second chapter marker after the first chapter number
        var secondChapterMatch = ChapterNumberRegex.Match(filename, chapterNumberEnd);
        if (secondChapterMatch.Success)
        {
            // Truncate the filename at the second chapter marker
            return filename.Substring(0, secondChapterMatch.Index).TrimEnd(' ', '-', '_');
        }

        return filename;
    }

    /// <summary>
    /// Checks if code is an Amazon ASIN
    /// </summary>
    /// <param name="asin"></param>
    /// <returns></returns>
    public static bool IsLikelyValidAsin(string? asin)
    {
        if (string.IsNullOrEmpty(asin)) return false;
        return AsinRegex.IsMatch(asin);
    }

    public static string? ParseComicVineIdFromComicInfoNote(string? note)
    {
        if (string.IsNullOrEmpty(note)) return null;
        var match = ComicVineScrapperRegex.Match(note);
        if (!match.Success) return null;

        return match.Groups["Id"].Value;
    }

    public static string? ParseMetronIdFromComicInfoNote(string? note)
    {
        if (string.IsNullOrEmpty(note)) return null;
        var match = MetronScrapperRegex.Match(note);
        if (!match.Success) return null;

        return match.Groups["Id"].Value;
    }


    [GeneratedRegex(SupportedExtensions, MatchOptions,  RegexTimeoutMs)]
    private static partial Regex SupportedExtensionsRegex();
    [GeneratedRegex(@"\d-{1}\d", MatchOptions,  RegexTimeoutMs)]
    private static partial Regex NumberRangeRegex();
    // Season 1, Season_02, Season 1 (Webtoon). Not Seasons of Blossom or 4 Seasons
    [GeneratedRegex(@"^season[\s_-]*(?<Volume>\d+)\b", MatchOptions,  RegexTimeoutMs)]
    private static partial Regex SeasonFolderRegex();

    public static bool IsSeasonFolder(string folder)
    {
        return SeasonFolderRegex().IsMatch(folder);
    }

    public static bool IsDefaultChapter(string? chapterNumber)
    {
        // Note: If chapterNumber is using minNumber, it will have a .0 at the end.
        return !string.IsNullOrEmpty(chapterNumber) && (chapterNumber.Equals(DefaultChapter) || chapterNumber.Equals(DefaultChapter + ".0"));
    }

    public static bool IsLooseLeafVolume(string? volumeNumber)
    {
        return !string.IsNullOrEmpty(volumeNumber) && (volumeNumber.Equals(LooseLeafVolume) || volumeNumber.Equals(LooseLeafVolume + ".0"));
    }

    private static readonly Dictionary<string, string> FontWeightLookup = new()
    {
        { "variable",    "1 1000" }, /* Special entry for variable fonts, sets weight to full range.
                                        Technically incorrect since most variable fonts generally don't
                                        support full 1-1000 range. Usually the lowest is 300
                                        with some going down to 100. Usually the highest is 800 with
                                        some going to 900 or 950. Setting '1 1000' should be fine since
                                        browsers should clamp to the lowest value the font file supports.
                                     */
        { "hairline",    "100" },
        { "thin",        "100" },
        { "ultralight",  "200" },
        { "ultra light", "200" },
        { "extralight",  "200" },
        { "extra light", "200" },
        { "light",       "300" },
        { "normal",      "400" },
        { "regular",     "400" },
        { "medium",      "500" },
        { "semibold",    "600" },
        { "semi bold",   "600" },
        { "demibold",    "600" },
        { "demi bold",   "600" },
        { "bold",        "700" },
        { "extrabold",   "800" },
        { "extra bold",  "800" },
        { "ultrabold",   "800" },
        { "ultra bold",  "800" },
        { "black",       "900" },
        { "heavy",       "900" },
        { "extrablack",  "950" },
        { "extraheavy",  "950" },
        { "extra black", "950" },
        { "extra heavy", "950" }
    };

    /// <summary>
    /// Parses a given filename into an EpubFont object.
    /// Filename will be passed through to the object.
    /// Callers are expected to update the filename with
    /// the full path for general use.
    /// </summary>
    /// <param name="fileName"></param>
    /// <returns></returns>
    public static EpubFont ParseEpubFontFromFilename(string fileName)
    {
        var nakedFileName = Path.GetFileNameWithoutExtension(fileName);

        var fontStyle = nakedFileName.Contains("italic", StringComparison.OrdinalIgnoreCase) ? "italic" : "normal";
        // Match longest descriptors first so specific weights (e.g. "extrabold") win over substrings (e.g. "bold")
        var fontWeight = FontWeightLookup
            .OrderByDescending(entry => entry.Key.Length)
            .FirstOrDefault(entry => nakedFileName.Contains(entry.Key, StringComparison.OrdinalIgnoreCase), new KeyValuePair<string, string>("normal", "400")).Value;

        var fontFamily = nakedFileName;
        var descriptorControlCharIndex = fontFamily.IndexOf('-');
        if (descriptorControlCharIndex >= 1)
        {
            fontFamily = fontFamily[..descriptorControlCharIndex];
        }

        fontFamily = CamelCaseRegex().Replace(fontFamily, " ");

        var fontName = nakedFileName;
        var axesControlCharIndex = fontName.IndexOf('_');
        if (axesControlCharIndex >= 1)
        {
            fontName = fontName[..axesControlCharIndex];
        }
        fontName = PrettifyFileName(fontName).Trim();

        var font = new EpubFont()
        {
            Family = fontFamily,
            Name = fontName,
            NormalizedName = Normalize(fontName),
            FileName = fileName,
            Style = fontStyle,
            Weight = fontWeight,
            Provider = FontProvider.User
        };

        return font;
    }
}

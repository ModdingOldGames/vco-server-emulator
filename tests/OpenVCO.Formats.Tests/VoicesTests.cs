using OpenVCO.Formats.Audio;

namespace OpenVCO.Formats.Tests;

/// <summary>Who is heard in a town, when, and with which clip (docs/voices.md).</summary>
public class VoicesTests
{
    private const string Header = "file,kind,sex,age,tongue,voice,author,page,licence\n";

    private static List<VoiceClip> Book(params string[] rows) => VoiceBook.Parse(Header + string.Join("\n", rows));

    private static List<VoiceClip> Plenty(bool words = false)
    {
        var rows = new List<string>();
        foreach (string sex in new[] { "woman", "man" })
            foreach (string voice in new[] { "a", "b" })
            {
                foreach (string kind in VoiceBook.Wordless)
                    for (int i = 0; i < 3; i++) rows.Add($"{sex}_{voice}_{kind}_{i}.ogg,{kind},{sex},any,,{sex} {voice},x,https://x,CC0");
                foreach (string kind in VoiceBook.Spoken.Where(k => words || k is "hello" or "welcome" or "morning" or "afternoon" or "evening")) rows.Add($"{sex}_{voice}_{kind}.ogg,{kind},{sex},any,en,{sex} {voice},x,https://x,CC0");
            }
        return Book([.. rows]);
    }

    private static VoiceDirector Director(List<VoiceClip> clips, int seed = 1) => new(clips, new Random(seed).NextDouble);

    [Fact]
    public void Every_shipped_clip_names_its_author_its_page_and_a_free_licence()
    {
        string path = Path.Combine(Root(), "data", "voices", VoiceBook.FileName);
        List<VoiceClip> clips = VoiceBook.Parse(File.ReadAllText(path));
        Assert.Equal(File.ReadAllLines(path).Count(l => l.Trim().Length > 0) - 1, clips.Count);
        Assert.Equal(clips.Count, clips.Select(c => c.File).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (VoiceClip c in clips)
        {
            Assert.Contains(c.Sex, new[] { "woman", "man", "both" });
            Assert.Contains(c.Age, new[] { "adult", "old", "any" });
            Assert.Equal(c.Generated ? "Apache-2.0" : "CC0", c.Licence);
            Assert.NotEqual("", c.Author);
            Assert.StartsWith("https://", c.Page);
            Assert.EndsWith(".ogg", c.File);
            Assert.Matches(@"^20\d\d-\d\d-\d\d$", c.Confirmed);
        }
    }

    [Fact]
    public void Every_clip_has_its_gain_and_it_only_turns_down()
    {
        string text = File.ReadAllText(Path.Combine(Root(), "data", "voices", VoiceBook.FileName));
        Assert.EndsWith(",gain", text.Split('\n')[0].Trim());
        List<VoiceClip> clips = VoiceBook.Parse(text);
        Assert.All(clips, c => Assert.InRange(c.Gain, -10f, 0f));
        // the loudest phrases of the owner's complaint (docs/voices.md, "Loudness") are the ones turned down most
        float Of(string file) => clips.Single(c => c.File == file).Gain;
        Assert.True(Of("el_w1_yes.ogg") < -5);
        Assert.True(Of("en_w2_yes.ogg") < -5);
        Assert.True(Of("it_w1_bye.ogg") > -1);
        Assert.InRange(new VoiceClip { Gain = -6 }.Volume, 0.49f, 0.51f);
        Assert.Equal(0f, Book("a.ogg,hello,man,adult,en,m,x,https://x,CC0")[0].Gain);
    }

    [Fact]
    public void Rows_that_cannot_be_used_are_left_out()
    {
        Assert.Empty(Book("a.ogg,scream,man,any,,v,x,p,CC0", "a.ogg,hello,man,any,,v,x,p,CC0", "../a.ogg,laugh,man,any,,v,x,p,CC0", ",laugh,man,any,,v,x,p,CC0"));
        Assert.Single(Book("a.ogg,Laugh,Man,,,,x,p,CC0"));
        // a yawn that may hold a word is only for those who speak the language
        List<VoiceClip> doubtful = Book("a.ogg,yawn,man,any,en,v,x,p,CC0");
        Assert.Null(Director(doubtful).Next(1, VoiceBody.Man, VoiceMoment.Tired, true, "", 23, 0));
        Assert.NotNull(Director(doubtful).Next(1, VoiceBody.Man, VoiceMoment.Tired, true, "en", 23, 0));
    }

    [Theory]
    [InlineData(3201004, VoiceBody.Woman)]
    [InlineData(3207106, VoiceBody.Woman)]
    [InlineData(3201005, VoiceBody.Man)]
    [InlineData(3206036, VoiceBody.Man)]
    [InlineData(3202039, VoiceBody.OldMan)]
    [InlineData(3201012, VoiceBody.OldMan)]
    [InlineData(3205030, VoiceBody.OldWoman)]
    [InlineData(3201065, VoiceBody.OldWoman)]
    [InlineData(3201009, VoiceBody.None)] // a boy
    [InlineData(3205033, VoiceBody.None)] // a girl
    [InlineData(3201011, VoiceBody.None)] // a soldier
    [InlineData(3205041, VoiceBody.None)] // a monk
    [InlineData(3201110, VoiceBody.None)] // a friar
    [InlineData(1, VoiceBody.None)]
    public void A_voice_fits_the_look(int model, VoiceBody body) => Assert.Equal(body, VoicePeople.Of(model));

    [Fact]
    public void Nobody_borrows_the_voice_of_the_other_sex_or_another_age()
    {
        List<VoiceClip> clips = Book("w.ogg,laugh,woman,adult,,w,x,p,CC0", "o.ogg,cough,man,old,,o,x,p,CC0", "q.ogg,hmm,?,any,,q,x,p,CC0");
        foreach ((VoiceBody body, string? only) in new[] { (VoiceBody.Woman, "w.ogg"), (VoiceBody.OldMan, "o.ogg"), (VoiceBody.Man, null), (VoiceBody.OldWoman, null), (VoiceBody.None, null) })
            for (int person = 1; person < 60; person++)
                foreach (VoiceMoment moment in Enum.GetValues<VoiceMoment>())
                    if (Director(clips, person).Next(person, body, moment, true, "en", 9, 1000) is { } c) Assert.Equal(only, c.File);
    }

    [Fact]
    public void Words_are_for_those_who_speak_the_language_and_fit_the_hour()
    {
        List<VoiceClip> clips = Plenty();
        foreach (float hour in new[] { 0f, 4.9f, 5f, 11.9f, 12f, 17.9f, 18f, 23.9f })
            for (int person = 1; person < 80; person++)
            {
                VoiceClip? stranger = Director(clips, person).Next(person, VoiceBody.Man, VoiceMoment.Greeting, true, "", hour, 0);
                Assert.True(stranger != null && stranger.Tongue.Length == 0);
                VoiceClip? english = Director(clips, person).Next(person, VoiceBody.Man, VoiceMoment.Greeting, true, "en", hour, 0);
                Assert.Equal("en", english!.Tongue);
                if (hour is < 5 or >= 12) Assert.NotEqual("morning", english.Kind);
                if (hour is < 12 or >= 18) Assert.NotEqual("afternoon", english.Kind);
                if (hour is >= 5 and < 18) Assert.NotEqual("evening", english.Kind);
            }
    }

    [Fact]
    public void Only_who_sells_bids_welcome()
    {
        List<VoiceClip> clips = Book("m.ogg,morning,woman,adult,en,a,x,p,CC0", "w.ogg,welcome,woman,adult,en,b,x,p,CC0", "y.ogg,yawn,both,any,,c,x,p,CC0");
        for (int person = 1; person < 60; person++)
        {
            Assert.Equal("w.ogg", Director(clips, person).Next(person, VoiceBody.Woman, VoiceMoment.Greeting, true, "en", 9, 0, seller: true)!.File);
            Assert.NotEqual("w.ogg", Director(clips, person).Next(person, VoiceBody.Woman, VoiceMoment.Greeting, true, "en", 9, 0)?.File);
        }
    }

    [Fact]
    public void One_voice_at_a_time_with_long_pauses_and_never_the_same_clip_twice_in_a_row()
    {
        VoiceDirector d = Director(Plenty());
        var random = new Random(5);
        var heard = new List<(double At, int Person, VoiceClip Clip, bool Asked)>();
        for (double now = 0; now < 4 * 3600; now += 0.5)
        {
            int person = random.Next(1, 25);
            bool asked = random.Next(200) == 0;
            var moment = (VoiceMoment)random.Next(0, 6);
            if (d.Next(person, person % 2 == 0 ? VoiceBody.Man : VoiceBody.Woman, moment, asked, "", 14, now) is not { } clip) continue;
            d.Began(person, clip, now, 1.5);
            heard.Add((now, person, clip, asked));
        }
        Assert.True(heard.Count > 100, "nobody is heard");
        for (int i = 1; i < heard.Count; i++)
        {
            Assert.NotEqual(heard[i - 1].Clip.File, heard[i].Clip.File);
            Assert.True(heard[i].At - heard[i - 1].At >= 2, "two voices at once");
            if (!heard[i].Asked) Assert.True(heard[i].At - heard[i - 1].At >= VoiceDirector.PassingPause, "too soon after another");
        }
        foreach (var own in heard.GroupBy(h => h.Person))
        {
            var times = own.ToList();
            for (int i = 1; i < times.Count; i++)
                Assert.True(times[i].At - times[i - 1].At >= (times[i].Asked ? VoiceDirector.AnswerPause : VoiceDirector.PersonPause) * (own.Key % 2 == 0 ? 2 : 1), "the same person too soon");
        }
        foreach (var clip in heard.GroupBy(h => h.Clip.File))
        {
            var times = clip.ToList();
            for (int i = 1; i < times.Count; i++)
                Assert.True(times[i].At - times[i - 1].At >= (times[i].Asked ? VoiceDirector.ClipAnswerPause : VoiceDirector.ClipPause), "the same clip too soon");
        }
        double man = double.MinValue;
        foreach (var h in heard.Where(h => h.Clip.Sex == "man"))
        {
            if (!h.Asked) Assert.True(h.At - man >= VoiceDirector.MenPause, "the men too often");
            man = h.At;
        }
        foreach (string kind in new[] { "cough", "sigh", "yawn" })
        {
            var times = heard.Where(h => h.Clip.Kind == kind).Select(h => h.At).ToList();
            for (int i = 1; i < times.Count; i++) Assert.True(times[i] - times[i - 1] >= VoiceDirector.KindPause, "a sick ward: " + kind);
        }
        Assert.True(heard.Count(h => h.Clip.Kind == "cough") * 10 < heard.Count, "too many coughs");
    }

    [Fact]
    public void Phrases_fit_the_moment_and_the_weather()
    {
        List<VoiceClip> clips = Plenty(words: true);
        HashSet<string> Said(VoiceMoment moment, float hour, bool fair, string tongue = "en") => [.. Enumerable.Range(1, 400)
            .Select(i => Director(clips, i).Next(i, VoiceBody.Man, moment, true, tongue, hour, 0, fair: fair)).Where(c => c is { Tongue.Length: > 0 }).Select(c => c!.Kind)];
        Assert.Equal(["hello", "morning", "yes"], Said(VoiceMoment.Greeting, 9, true).Order());
        Assert.Equal(["careful", "fair", "heat", "afternoon", "hello"], Said(VoiceMoment.Passing, 14, true).OrderBy(k => Array.IndexOf(new[] { "careful", "fair", "heat", "afternoon", "hello" }, k)));
        Assert.Equal(["careful", "evening", "hello"], Said(VoiceMoment.Passing, 22, true).Order());
        Assert.Equal(["careful", "hello", "morning"], Said(VoiceMoment.Passing, 9, false).Order());
        Assert.Equal(["news"], Said(VoiceMoment.Talking, 14, false));
        Assert.Equal(["bye"], Said(VoiceMoment.Farewell, 14, true));
        Assert.Empty(Said(VoiceMoment.Farewell, 14, true, ""));
        Assert.Empty(Said(VoiceMoment.Beggar, 14, true));
        // without words there is no goodbye at all, and not a laugh instead
        Assert.All(Enumerable.Range(1, 50), i => Assert.Null(Director(clips, i).Next(i, VoiceBody.Man, VoiceMoment.Farewell, true, "", 14, 0)));
    }

    [Fact]
    public void A_goodbye_may_follow_the_greeting_and_a_man_with_words_waits_no_longer_than_a_woman()
    {
        VoiceDirector d = Director(Plenty(words: true));
        VoiceClip hello = d.Next(2, VoiceBody.Man, VoiceMoment.Greeting, true, "en", 9, 0)!;
        d.Began(2, hello, 0, 1.5);
        Assert.Null(d.Next(2, VoiceBody.Man, VoiceMoment.Farewell, true, "en", 9, VoiceDirector.FarewellPause - 1));
        Assert.Equal("bye", d.Next(2, VoiceBody.Man, VoiceMoment.Farewell, true, "en", 9, VoiceDirector.FarewellPause)!.Kind);
        Assert.NotNull(d.Next(2, VoiceBody.Man, VoiceMoment.Greeting, true, "en", 9, VoiceDirector.AnswerPause));
        Assert.Null(d.Next(2, VoiceBody.Man, VoiceMoment.Greeting, true, "", 9, VoiceDirector.AnswerPause));
        Assert.NotNull(d.Next(4, VoiceBody.Man, VoiceMoment.Passing, false, "en", 9, VoiceDirector.PassingPause));
        Assert.Null(d.Next(4, VoiceBody.Man, VoiceMoment.Passing, false, "", 9, VoiceDirector.PassingPause));
    }

    /// <summary>The owner heard no voices when talking (0.2.0): in a talk there are always words, in every language and body, also the second time.</summary>
    [Fact]
    public void An_npc_greets_with_words_at_every_talk()
    {
        List<VoiceClip> clips = VoiceBook.Parse(File.ReadAllText(Path.Combine(Root(), "data", "voices", VoiceBook.FileName)));
        foreach (string tongue in clips.Select(c => c.Tongue).Where(t => t.Length > 0).Distinct())
            foreach (VoiceBody body in new[] { VoiceBody.Woman, VoiceBody.Man, VoiceBody.OldWoman, VoiceBody.OldMan })
            {
                VoiceDirector d = Director(clips);
                for (int talk = 0; talk < 60; talk++)
                {
                    int person = 1 + talk / 2 % 5; // twice in a row with each of five
                    double now = talk * 20;
                    float hour = talk % 24;
                    VoiceClip? c = d.Talk(person, body, false, tongue, hour, now);
                    Assert.True(c != null, $"{tongue} {body}: silent at talk {talk}");
                    Assert.Equal(tongue, c!.Tongue);
                    bool woman = body is VoiceBody.Woman or VoiceBody.OldWoman;
                    Assert.True(c.Fits(body) || c.Fits(woman ? VoiceBody.Woman : VoiceBody.Man)); // the old may borrow a younger voice
                    Assert.Contains(c.Kind, new[] { "hello", "morning", "afternoon", "evening", "welcome" });
                    d.Began(person, c, now, 1.5, talk: true);
                    VoiceClip? bye = d.Talk(person, body, true, tongue, hour, now + 5);
                    if (bye != null) { Assert.Equal(tongue, bye.Tongue); d.Began(person, bye, now + 5, 1.5, talk: true); }
                }
            }
    }

    [Fact]
    public void A_talk_waits_for_no_passer_by_but_not_for_the_same_npc_twice_at_once()
    {
        VoiceDirector d = Director(Plenty(words: true));
        VoiceClip street = d.Next(9, VoiceBody.Woman, VoiceMoment.Passing, false, "en", 9, 0)!;
        d.Began(9, street, 0, 3);
        VoiceClip? hello = d.Talk(2, VoiceBody.Man, false, "en", 9, 1);
        Assert.NotNull(hello);
        d.Began(2, hello!, 1, 1.5, talk: true);
        Assert.Null(d.Talk(3, VoiceBody.Man, false, "en", 9, 2)); // one voice at a time
        Assert.Null(d.Talk(2, VoiceBody.Man, false, "en", 9, VoiceDirector.TalkPause));
        Assert.Equal("bye", d.Talk(2, VoiceBody.Man, true, "en", 9, 1 + VoiceDirector.TalkFarewellPause)!.Kind);
        VoiceClip bye = d.Talk(2, VoiceBody.Man, true, "en", 9, 1 + VoiceDirector.TalkFarewellPause)!;
        d.Began(2, bye, 5, 1.5, talk: true);
        Assert.NotNull(d.Talk(2, VoiceBody.Man, false, "en", 9, 5 + VoiceDirector.TalkFarewellPause)); // back after his goodbye
        Assert.Null(d.Talk(4, VoiceBody.None, false, "en", 9, 100));
    }

    [Theory]
    [InlineData(3201004, VoiceBody.Woman)]
    [InlineData(3205008, VoiceBody.Woman)] // Elizabeth
    [InlineData(3201035, VoiceBody.Man)] // Shakespeare
    [InlineData(3201110, VoiceBody.Man)] // the alchemist in his hood
    [InlineData(3207105, VoiceBody.Man)]
    [InlineData(3201021, VoiceBody.OldMan)] // the missionary
    [InlineData(3201057, VoiceBody.None)] // a boy
    public void Who_is_silent_in_the_street_greets_in_a_talk(int model, VoiceBody body) => Assert.Equal(body, VoicePeople.InTalk(model));

    [Fact]
    public void A_beggar_only_sighs_or_coughs_and_seldom()
    {
        VoiceDirector d = Director(Plenty(), 3);
        var times = new List<double>();
        for (double now = 0; now < 3 * 3600; now += 5)
            if (d.Next(7, VoiceBody.Man, VoiceMoment.Beggar, false, "", 12, now) is { } c)
            {
                Assert.Contains(c.Kind, new[] { "sigh", "cough" });
                d.Began(7, c, now, 1);
                times.Add(now);
            }
        Assert.InRange(times.Count, 2, 12);
    }

    [Fact]
    public void A_person_keeps_one_voice_and_one_pitch()
    {
        List<VoiceClip> clips = Plenty();
        for (int person = 1; person < 40; person++)
        {
            Assert.InRange(VoiceDirector.Pitch(person), 0.96f, 1.04f);
            var voices = new HashSet<string>();
            for (int seed = 0; seed < 20; seed++)
            {
                voices.Add(Director(clips, seed).Next(person, VoiceBody.Woman, VoiceMoment.Greeting, true, "en", 9, 0)!.Voice);
                voices.Add(Director(clips, seed).Next(person, VoiceBody.Woman, VoiceMoment.Talking, true, "", 9, 0)!.Voice);
            }
            Assert.Single(voices);
        }
        Assert.True(Enumerable.Range(1, 40).Select(VoiceDirector.Pitch).Distinct().Count() > 30, "all sound alike");
    }

    [Theory]
    [InlineData(VoiceBody.Woman, false, 9f, new[] { "morning", "hello", "yes" })]
    [InlineData(VoiceBody.Woman, false, 14f, new[] { "afternoon", "hello", "yes" })]
    [InlineData(VoiceBody.Woman, false, 20f, new[] { "evening", "hello", "yes" })]
    [InlineData(VoiceBody.Woman, true, 9f, new[] { "welcome", "hello", "yes" })]
    [InlineData(VoiceBody.Man, true, 9f, new[] { "welcome", "hello", "yes" })]
    [InlineData(VoiceBody.OldMan, true, 9f, new[] { "welcome" })]
    public void The_English_greet_with_the_shipped_clips(VoiceBody body, bool seller, float hour, string[] kinds)
    {
        List<VoiceClip> clips = VoiceBook.Parse(File.ReadAllText(Path.Combine(Root(), "data", "voices", VoiceBook.FileName)));
        var said = new HashSet<string>();
        for (int person = 1; person < 60; person++)
        {
            said.Add(Director(clips, person).Next(person, body, VoiceMoment.Greeting, true, "en", hour, 0, seller)!.Kind);
            VoiceClip? stranger = Director(clips, person).Next(person, body, VoiceMoment.Greeting, true, "", hour, 0, seller);
            Assert.True(stranger == null || stranger.Tongue.Length == 0, "English from a stranger");
        }
        Assert.Equal(kinds.Order(), said.Order());
    }

    /// <summary>These four were made anew: their people have a voice of their own again and every phrase of it.</summary>
    [Theory]
    [InlineData("en", VoiceBody.Man, "en m1")]
    [InlineData("tr", VoiceBody.Man, "tr m3")]
    [InlineData("vi", VoiceBody.Man, "vi m3")]
    [InlineData("tr", VoiceBody.Woman, "tr w1")]
    public void The_new_voices_are_heard(string tongue, VoiceBody body, string voice)
    {
        List<VoiceClip> clips = Shipped();
        Assert.Equal(5, clips.Count(c => c.Voice == voice));
        Assert.Contains(Enumerable.Range(1, 200), i => Director(clips, i).Next(i, body, VoiceMoment.Greeting, true, tongue, 9, 0)!.Voice == voice);
    }

    /// <summary>Elizabeth answered a goodbye with "good afternoon": a greeting is never a goodbye, and who has none parts in silence.</summary>
    [Fact]
    public void Nobody_parts_with_anything_but_a_goodbye()
    {
        List<VoiceClip> clips = Shipped();
        foreach (string tongue in clips.Select(c => c.Tongue).Where(t => t.Length > 0).Distinct())
            foreach (VoiceBody body in new[] { VoiceBody.Man, VoiceBody.Woman, VoiceBody.OldMan, VoiceBody.OldWoman })
                for (int person = 1; person < 60; person++)
                {
                    float hour = person * 7 % 24;
                    VoiceClip? talk = Director(clips, person).Talk(person, body, true, tongue, hour, 0, place: person % 7 - 1);
                    Assert.True(talk is null or { Kind: "bye" }, $"{talk?.File} as a goodbye");
                    VoiceClip? street = Director(clips, person).Next(person, body, VoiceMoment.Farewell, true, tongue, hour, 0);
                    Assert.True(street is null or { Kind: "bye" }, $"{street?.File} as a goodbye");
                    // only the English women have no speaker with a greeting for every hour and a goodbye
                    Assert.Equal(tongue == "en" && body is (VoiceBody.Woman or VoiceBody.OldWoman), talk == null);
                }
    }

    /// <summary>Everybody keeps speaker and pitch at every hour, and people who stand together do not share them.</summary>
    [Fact]
    public void Neighbours_have_different_voices_and_everybody_keeps_his()
    {
        List<VoiceClip> clips = Shipped();
        foreach (string tongue in clips.Select(c => c.Tongue).Where(t => t.Length > 0).Distinct())
            foreach (VoiceBody body in new[] { VoiceBody.Man, VoiceBody.Woman })
            {
                var heard = new HashSet<(string, float)>();
                for (int place = 0; place < 3; place++)
                {
                    (string Voice, float Pitch) own = Director(clips).TalkVoice(1000 + place, body, tongue, place);
                    Assert.True(heard.Add(own), $"{tongue} {body}: places share {own}");
                    Assert.InRange(own.Pitch, 0.96f, 1.04f);
                    for (int hour = 0; hour < 24; hour++)
                        Assert.Equal(own.Voice, Director(clips, hour).Talk(1000 + place, body, false, tongue, hour, 0, seller: hour % 2 == 0, place: place)!.Voice);
                }
            }
        // two speakers: the first two neighbours differ by speaker, not only by pitch
        Assert.NotEqual(Director(clips).TalkVoice(1, VoiceBody.Man, "zh", 0).Voice, Director(clips).TalkVoice(2, VoiceBody.Man, "zh", 1).Voice);
    }

    [Fact]
    public void Places_differ_within_thirty_metres_and_do_not_depend_on_the_order()
    {
        (int, string, float, float)[] people = [(5, "a", 0, 0), (3, "a", 10, 0), (9, "a", 20, 0), (7, "b", 1, 0), (8, "a", 200, 0)];
        Dictionary<int, int> places = VoiceNeighbours.Places(people);
        Assert.Equal(places, VoiceNeighbours.Places(people.Reverse()));
        Assert.Equal(3, new[] { places[5], places[3], places[9] }.Distinct().Count());
        Assert.Equal(0, places[7]); // another language or sex
        Assert.Equal(0, places[8]); // far away
        // a crowd: more people than places, and still a number for each
        Assert.All(VoiceNeighbours.Places(Enumerable.Range(1, 20).Select(i => (i, "a", (float)i, 0f))).Values, p => Assert.InRange(p, 0, VoiceNeighbours.Count - 1));
    }

    [Fact]
    public void The_German_without_careful_and_the_Italian_without_welcome_speak_all_the_same()
    {
        List<VoiceClip> clips = Shipped();
        Assert.DoesNotContain(clips, c => c.File is "de_w1_careful.ogg" or "it_m1_welcome.ogg");
        List<VoiceClip?> passing = [.. Enumerable.Range(1, 200).Select(i => Director(clips, i).Next(i, VoiceBody.Woman, VoiceMoment.Passing, false, "de", 20, 0))];
        Assert.DoesNotContain(null, passing);
        Assert.Contains(passing, c => c!.File == "de_w1_yes.ogg");
        // hums stay as frequent as for everybody else (four in ten)
        Assert.InRange(passing.Count(c => c!.Tongue.Length == 0), 50, 110);
        for (int i = 1; i < 200; i++)
        {
            VoiceClip seller = Director(clips, i).Next(i, VoiceBody.Man, VoiceMoment.Greeting, true, "it", 9, 0, seller: true)!;
            Assert.Equal("it", seller.Tongue);
            VoiceClip other = Director(clips, i).Next(i, VoiceBody.Man, VoiceMoment.Greeting, true, "it", 9, 0)!;
            Assert.Equal("it", other.Tongue);
        }
    }

    [Fact]
    public void In_every_language_men_women_and_the_old_have_words_and_only_their_own()
    {
        List<VoiceClip> clips = Shipped();
        List<string> tongues = [.. clips.Where(c => c.Generated).Select(c => c.Tongue).Distinct()];
        Assert.Equal(18, tongues.Count);
        foreach (string tongue in tongues)
            foreach (VoiceBody body in new[] { VoiceBody.Man, VoiceBody.Woman, VoiceBody.OldMan })
            {
                bool words = false;
                for (int person = 1; person < 60; person++)
                {
                    var spoken = new HashSet<string>();
                    foreach (VoiceMoment moment in Enum.GetValues<VoiceMoment>())
                        for (int seed = 0; seed < 6; seed++)
                            if (Director(clips, seed).Next(person, body, moment, true, tongue, 14, 0, fair: true) is { Generated: true } c)
                            {
                                Assert.Equal(tongue, c.Tongue);
                                spoken.Add(c.Voice);
                            }
                    Assert.True(spoken.Count <= 1, $"{tongue} {body} {person} speaks with several voices: {string.Join(", ", spoken)}");
                    words |= spoken.Count == 1;
                }
                Assert.True(words, $"{tongue} {body} has no words");
            }
    }

    private static List<VoiceClip> Shipped() => VoiceBook.Parse(File.ReadAllText(Path.Combine(Root(), "data", "voices", VoiceBook.FileName)));

    private static string Root()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "data", "voices"))) dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("data/voices");
    }
}

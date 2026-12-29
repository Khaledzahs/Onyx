using System.IO;
using System.Text.Json;

namespace Onyx.Checks;

/// <summary>A made-up hospital in the shape of the owner's files. Nobody in it exists, and no number is one of theirs.</summary>
internal static class TaibaSample
{
    /// <param name="first">The first day of the roster, which has seven. The snapshot is of that day.</param>
    public static string Write(string root, DateTime first)
    {
        var skill = Path.Combine(root, "reply-assistant", "skill");
        Directory.CreateDirectory(Path.Combine(skill, "data"));
        string Day(int n) => first.AddDays(n).ToString("yyyy-MM-dd");
        void Put(string file, object what) => File.WriteAllText(Path.Combine(skill, "data", file + ".json"), JsonSerializer.Serialize(what));
        object Doctor(string en, string ar, string department, string grade, int? fee, object day) => new
        {
            name_en = en, name_ar = ar, department, department_ar = department == "Cardiology" ? "القلب" : "الأسنان", grade, fee_kwd = fee, age_group = "Adults", focus = "",
            staff_only = new { booking_mode = "secret booking word", clinic_note = "" }, reply_ar = "", reply_en = "",
            schedule = Enumerable.Range(0, 7).ToDictionary(Day, n => n == 1 ? new { state = "off", roster = "O" } : day),
        };
        var clinic = new { state = "clinic", hours = new[] { "09:00-13:00", "16:00-20:00" }, roster = "x" };
        Put("doctors", new[]
        {
            Doctor("Dr. Velda Norrin Quillam", "د. فيلدا نورين كويلام", "Cardiology", "Consultant", 41, clinic),
            Doctor("Tobren Al Haskett", "توبرين الهاسكت", "Cardiology", "Specialist", 23, new { state = "oncall", oncall = new[] { "20:00-08:00" } }),
            Doctor("Tobren Mizzle", "توبرين ميزل", "Dental Surgery", "Specialist", 19, clinic),
            Doctor("Orsina Feltrap", "اورسينا فلتراب", "Dental Surgery", "Registrar", null, new { state = "leave" }),
            Doctor("Wendrick Plomley", "ويندريك بلوملي", "Dental Surgery", "Consultant", 37, clinic),
        });
        Put("services", new object[]
        {
            new { t = "lab", code = "ZZT0016", en = "Quorium D", ar = "كوريوم د", group = "Vitamins", price = 12.5, result = new { en = "2 days", ar = "يومان" }, details = new[] { new { k = "Preparation", v = "Fast for 10 hours", vAr = "صيام" } }, aliases = new[] { "sunny quorium" } },
            new { t = "lab", code = "ZZT0017", en = "Quorium D Total Panel", ar = "كوريوم د الكامل", group = "Vitamins", price = 30, aliases = Array.Empty<string>() },
            new { t = "imaging", code = "ZZR0101", en = "MRI Elbow Left", ar = "رنين الكوع الايسر", group = "MRI", price = 90 },
            new { t = "imaging", code = "ZZR0102", en = "MRI Elbow Right", ar = "رنين الكوع الايمن", group = "MRI", price = 95 },
            new { t = "imaging", code = "ZZR0200", en = "MRI Whole Leg", ar = "رنين الساق", group = "MRI", price_note = new { en = "Price not confirmed" } },
            new { t = "lab", code = "ZZT0030", en = "Brindle Factor", ar = "عامل بريندل", group = "Hormones", price = 8, companions = new[] { new { code = "ZZT0031", en = "Brindle Two" } } },
            new { t = "lab", code = "ZZT0050", en = "Zellin Count", ar = "عد زيلين", group = "Lab", price = 6, price_note = new { en = "Only with a referral" } },
            new { t = "lab", code = "ZZT0040", en = "Marrowic Acid", ar = "حمض ماروويك", group = "Lab", price = 7 },
            new { t = "clinic", en = "Wexley Peel", ar = "تقشير", group = "Skin", price_note = new { en = "From 65 KWD" }, not_active = true },
            new { t = "clinic", en = "Wexley Laser", ar = "ليزر", group = "Skin", price_note = new { en = "Ask department" } },
        });
        Put("meta", new { snapshot = Day(0), schedule_first = Day(0), schedule_last = Day(6), repo_commit = "0000000" });
        Put("atlas", new[] { new { group = "Bones", en = "Knee ache", ar = "الم الركبة", complaints = "stiff knee, sore knee", rank = new[] { new[] { "Dr. Orsina Al Veltrup (PT)", "first choice" }, new[] { "Tobren Mizzle", "second choice" } } }, new { group = "Heart", en = "Fast heartbeat", ar = "خفقان", complaints = "palpitations", rank = new[] { new[] { "Velda Norrin Quillam", "first choice" } } } });
        Put("delivery", new { source = "made up", inclusions = new[] { new[] { "Baby blanket", "بطانية" } }, additional = new[] { new[] { "Water birth pool", "حوض", "77" } } });
        Put("templates", new { scripts = new[] { new { id = "late", title = new { en = "Long wait" }, body_en = "We are sorry for the long wait." } }, emails = new[] { new { id = "it", to = new[] { "secret.address@example.com" }, body = new { en = "The printer is broken." } } } });
        File.WriteAllText(Path.Combine(skill, "SKILL.md"), "# Made up\n\nWendrick Plomley: not a line of that part\n\n## Owner-confirmed facts not in the website data\n\n- Dr. Wendrick Plomley's fee is 44 KWD.\n- Marrowic acid is not offered on Fridays.\n\n## Style\n\nQuorium D is written like this.\n");
        return root;
    }

    /// <summary>The snapshot of the site beside it, as tools/taiba/snapshot.py writes it: the same people with more fields, one new fee, and what only the site lists.</summary>
    /// <param name="day">When it was taken. The roster in it is the one of <see cref="Write"/>.</param>
    public static string Site(string folder, string root, DateTime day)
    {
        Directory.CreateDirectory(folder);
        var data = Path.Combine(root, "reply-assistant", "skill", "data");
        foreach (var file in new[] { "services", "atlas", "templates", "meta" }) File.Copy(Path.Combine(data, file + ".json"), Path.Combine(folder, file + ".json"), true);
        void Put(string file, object what) => File.WriteAllText(Path.Combine(folder, file + ".json"), JsonSerializer.Serialize(what));
        var meta = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(data, "meta.json")))!;
        meta["snapshot"] = day.ToString("yyyy-MM-dd");
        Put("meta", meta);
        var doctors = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(data, "doctors.json")))!.AsArray();
        void More(int n, string floor, string? extension, string kind) { (doctors[n]!["floor"], doctors[n]!["booking"], doctors[n]!["reply_en"]) = (floor, "Walk-in", $"Script number {n}"); if (extension is not null) (doctors[n]!["extension"], doctors[n]!["extension_kind"]) = (extension, kind); }
        More(0, "1", "301", "direct"); More(1, "1", "300", "clinic"); More(2, "G", null, "");
        doctors[1]!["fee_kwd"] = 24;
        Put("doctors", doctors);
        Put("delivery", new
        {
            source = "made up", rooms = new[] { new { id = "plain", en = "Plain Room", ar = "غرفة عادية", extraNight = 61 }, new { id = "cloud", en = "Cloud Suite", ar = "جناح السحاب", extraNight = 83 } },
            types = new[] { new { id = "normal", en = "Normal Delivery", ar = "ولادة طبيعية", nights = 2, prices = new { plain = 511, cloud = 722 } }, new { id = "cesarean", en = "Cesarean Delivery", ar = "ولادة قيصرية", nights = 3, prices = new { plain = 633, cloud = 844 } } },
            additional = new object[] { new object[] { "Water birth pool", "حوض", 77 } },
        });
        object Ext(string ext, string kind, string en, string ar, string department, string role = "") => new { ext, kind, en, ar, department, role, role_ar = "", doctor = false };
        Put("site", new
        {
            extensions = new[]
            {
                Ext("300", "department", "Cardiology", "القلب", "Cardiology"), Ext("301", "contact", "Dr. Velda Norrin Quillam", "د. فيلدا نورين كويلام", "Cardiology"), Ext("302", "contact", "Marbeth Sool", "ماربث سول", "Cardiology", "Coordinator"),
                Ext("410 / 411", "department", "Dental Surgery", "الأسنان", "Dental Surgery"), Ext("", "department", "Bone Care", "العظام", "Bone Care"), Ext("520", "contact", "Garlen Toft", "غارلن توفت", "Bone Care"),
                Ext("605", "department", "Ward 5", "الجناح الخامس", "Ward 5"), Ext("606", "department", "Ward 6", "الجناح السادس", "Ward 6"),
            },
            departments = new object[]
            {
                new { key = "Cardiology", en = "Cardiology", ar = "القلب", aliases = new[] { "Heart Institute" } }, new { key = "Dental Surgery", en = "Dental Surgery", ar = "الأسنان", aliases = Array.Empty<string>() },
                new { key = "Bone Care", en = "Bone Care", ar = "العظام", aliases = Array.Empty<string>() }, new { key = "Ward 5", en = "Ward 5", ar = "الجناح الخامس", aliases = Array.Empty<string>() }, new { key = "Ward 6", en = "Ward 6", ar = "الجناح السادس", aliases = Array.Empty<string>() },
            },
            guide = new[] { new { section = "department guide", en = "Bone Care", ar = "العظام", text = "Floor: B floor. Splints; casts", text_ar = "Floor: الدور ب. جبائر" }, new { section = "emergency", en = "Code Plaid", ar = "كود بلايد", text = "Code Plaid means that the lift is stuck. Say it twice.", text_ar = "المصعد معطل" }, new { section = "booking rule", en = "Doctor not known", ar = "الطبيب غير معروف", text = "Book by the priority list.", text_ar = "حسب الاولوية" } },
        });
        return folder;
    }

    /// <summary>Documents as they stand in the project.</summary>
    public static (string File, string Text)[] Papers =>
    [
        ("AGENTS.md", "# The project\n\nIt runs in a browser.\n\n## Clinic hours\n\nThe page shows every session as ending a quarter of an hour early, because the last patient needs that time.\n\n## Accounts\n\nCall the caretaker at 5550 1234 about the boiler room.\nThe boiler room password: hunter2222\n"),
        ("PRODUCT.md", "# Product\n\n## Constraints\n\n- **Pages:** Greenhouse (internal), Doctors (one page: All\n  doctors · Moonlight shift), Services, Break.\n- **Colours:** purple.\n"),
        ("CHANGELOG.md", "# Changelog\n\n## 3.2\n\nThe calendar got a purple border.\n\n## 3.1\n\nThe calendar got a printer button.\n"),
    ];
}

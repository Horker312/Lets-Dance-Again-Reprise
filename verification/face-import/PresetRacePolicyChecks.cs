using System.IO;
using System.Text;
using FaceAssets;

internal static partial class Program
{
    sealed class InlineRaceProgress(List<string> stages):IProgress<string>{public void Report(string stage)=>stages.Add(stage);}

    sealed class RaceCheckpointAdapter : IHeadPartResourceAdapter
    {
        public int Calls;
        public bool Supports(string plugin)=>plugin.Equals("RacePolicy.esp",StringComparison.OrdinalIgnoreCase);
        public List<HeadPartRecords.Record> Resolve(string id,GameResources resources,List<string> notes,string? exportedName=null){Calls++;return [];}
    }

    static void CheckPresetRacePolicy(string workspace,Action<bool,string> check)
    {
        string data=Path.Combine(workspace,"preset-race-policy");
        Directory.CreateDirectory(data);
        const string plugin="RacePolicy.esp";
        byte[] Text(string value)=>Encoding.UTF8.GetBytes(value+"\0");
        byte[] Id(uint value)=>BitConverter.GetBytes(value);
        byte[] RaceData(bool playable){var data=new byte[164];data[32]=(byte)(playable?1:0);return data;}
        using(var writer=new BinaryWriter(File.Create(Path.Combine(data,plugin))))
        {
            void Record(string tag,uint id,params (string,byte[])[] fields)
            {
                writer.Write(Encoding.ASCII.GetBytes(tag));
                writer.Write(fields.Sum(f=>f.Item2.Length+6));
                writer.Write(0);writer.Write(id);writer.Write(0L);
                foreach(var (name,bytes) in fields)
                {writer.Write(Encoding.ASCII.GetBytes(name));writer.Write((ushort)bytes.Length);writer.Write(bytes);}
            }
            Record("TES4",0);
            Record("KYWD",0x800,("EDID",Text("Vampire")));
            Record("RACE",0x801,("EDID",Text("TestRace")),("DATA",RaceData(true)));
            Record("RACE",0x802,("EDID",Text("TestRaceVampire")),("KWDA",Id(0x800)),("NAM8",Id(0x801)));
            Record("RACE",0x803,("EDID",Text("WerewolfBeastRace")));
            Record("RACE",0x804,("EDID",Text("OtherRace")),("NAM8",Id(0x801)),("DATA",RaceData(false)));
            Record("RACE",0x805,("EDID",Text("IndependentVampireRace")),("KWDA",Id(0x800)));
            Record("RACE",0x806,("EDID",Text("TransformedTest")),("KWDA",Id(0x800)),("NAM8",Id(0x801)));
            Record("RACE",0x807,("EDID",Text("TestRaceWerewolf")));
            Record("FLST",0x810,("LNAM",Id(0x801)),("LNAM",Id(0x802)),("LNAM",Id(0x803)),("LNAM",Id(0x999)));
            Record("HDPT",0x820,("RNAM",Id(0x810)));
            Record("RACE",0x808,("EDID",Text("CustomPlayableRace")),("DATA",RaceData(true)));
            Record("FLST",0x811,("LNAM",Id(0x801)),("LNAM",Id(0x804)));
            Record("HDPT",0x821,("RNAM",Id(0x811)),("PNAM",Id(1)),("DATA",new byte[]{4}),
                ("EDID",Text("TestHead")),("MODL",Text("missing-test-head.nif")));
        }
        var resources=new GameResources(data);
        var db=new HeadPartRecords(resources);
        db.Load(plugin);
        HeadPartRecords.Record Get(uint id)=>db.Get($"{plugin}|{id:X6}")??throw new InvalidOperationException("Missing synthetic record");
        var basis=Get(0x801);var vampire=Get(0x802);var beast=Get(0x803);
        var other=Get(0x804);var independent=Get(0x805);var transformed=Get(0x806);var namedWolf=Get(0x807);
        var notes=new List<string>();
        var fallback=new HeadPartRecords.Record{Id="Skyrim.esm|000019",Kind="RACE",Fields=[("DATA",RaceData(true)),("EDID",Text("DefaultRace"))]};
        check(fallback.IsPlayableRace&&!fallback.IsPlayerCreationRace&&db.PlayerRaceCandidates([basis,fallback],notes).SequenceEqual(new[]{basis}),"engine DefaultRace excluded even if flagged playable");
        check(basis.IsPlayableRace&&!other.IsPlayableRace,"RACE DATA flags at 0x20 determine player availability");
        check(db.PlayerRaceCandidates([basis,other],notes).SequenceEqual(new[]{basis}),"quest/non-playable race sharing morph data excluded from auto inference");
        check(db.PlayerRaceCandidates([other],notes).Length==0,"non-playable only does not become player inference fallback");
        var valid=db.ResolveFaceRaces(Get(0x820));
        check(valid.Length==3&&resources.Notes.Any(n=>n.Contains("Invalid race list member")),"invalid FLST member does not remove valid race records");
        check(db.PreferBaseRaces(valid,notes).SequenceEqual(new[]{basis}),"base race preferred over vampire and beast variants");
        check(db.PreferBaseRaces([basis,other,independent],notes).SequenceEqual(new[]{basis,other,independent}),"independent vampire race and normal race sharing a morph race preserved");
        check(db.PreferBaseRaces([vampire],notes).SequenceEqual(new[]{vampire}),"sole vampire race remains supported");
        check(db.PreferBaseRaces([beast],notes).SequenceEqual(new[]{beast}),"sole beast race remains supported");
        check(db.PreferBaseRaces([basis,transformed,namedWolf],notes).SequenceEqual(new[]{basis}),"keyword plus direct local relationship and conventional werewolf pair excluded from inference");
        check(notes.Any(n=>n.Contains("Race transformation variant excluded")),"inference decision is diagnosed");

        // The principal NIF deliberately does not exist. The preflight must still
        // show the metadata-derived races and stop before any geometry evaluation.
        string slot=Path.Combine(data,"race-checkpoint.jslot");
        const string slotJson="""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"RacePolicy.esp|821"}]}""";
        File.WriteAllText(slot,slotJson);
        var stages=new List<string>();
        int calls=0;
        string? Select(RaceMenuImport.RaceSelection request)
        {
            calls++;
            check(request.PresetPath==slot&&request.PresetHash==ImportFiles.Digest(slot)&&request.Gender=="female","race checkpoint uses exact preset snapshot and inferred sex");
            check(request.SuggestedRaceId==basis.Id&&request.Choices.Any(r=>r.Id==basis.Id&&r.Compatible)&&
                request.Choices.Any(r=>r.Id==Get(0x808).Id&&!r.Compatible)&&request.Choices.All(r=>r.Id!=other.Id),
                "checkpoint suggests ordinary playable race, offers custom playable race, excludes quest race");
            check(stages.Last()=="race"&&!stages.Contains("parts"),"race selection precedes face evaluation");
            return Get(0x808).Id;
        }
        var chosen=RaceMenuImport.Load(slot,data,context:new ImportContext{Progress=new InlineRaceProgress(stages),SelectRace=Select});
        check(calls==1&&chosen.Scene.SelectedRaceId==Get(0x808).Id&&chosen.Scene.EvaluatedRaceId==Get(0x808).Id&&stages.Contains("parts"),
            "first import evaluates only the confirmed race even when HeadPart compatibility is unverified");
        var checkpoint=new RaceMenuImport.RaceSelection(slot,ImportFiles.Digest(slot),"female",chosen.Scene.PlayerRaces,basis.Id);
        check(RaceMenuImport.TryReuseRace(chosen.Scene,checkpoint,out var saved)&&saved==Get(0x808).Id,"same committed valid explicit race reused");
        check(!RaceMenuImport.TryReuseRace(chosen.Scene,checkpoint with{Choices=checkpoint.Choices.Where(r=>r.Id!=saved).ToArray()},out _),"removed custom race requires a new choice");
        check(!RaceMenuImport.TryReuseRace(chosen.Scene,checkpoint with{PresetHash="changed"},out _),"changed preset does not reuse choice");
        check(!RaceMenuImport.TryReuseRace(chosen.Scene,checkpoint with{PresetPath=slot+".other"},out _),"same hash at different path does not authorize reuse");
        stages.Clear();
        bool cancelled=false;
        try{RaceMenuImport.Load(slot,data,context:new ImportContext{Progress=new InlineRaceProgress(stages),SelectRace=_=>null});}
        catch(OperationCanceledException){cancelled=true;}
        check(cancelled&&stages.Last()=="race"&&!stages.Contains("parts"),"dismissal cancels before face evaluation");
        stages.Clear();
        bool rejected=false;
        try{RaceMenuImport.Load(slot,data,context:new ImportContext{Progress=new InlineRaceProgress(stages),SelectRace=_=>other.Id});}
        catch(InvalidDataException){rejected=true;}
        check(rejected&&!stages.Contains("parts"),"non-playable explicit choice rejected before face evaluation");
        var automatic=RaceMenuImport.Load(slot,data,context:new ImportContext{SelectRace=_=>""});
        check(automatic.Scene.SelectedRaceId==null&&automatic.Scene.EvaluatedRaceId==basis.Id,"explicit automatic choice preserves inferred race without storing an override");
        check(RaceMenuImport.TryReuseRace(automatic.Scene,checkpoint,out var auto)&&auto=="","unambiguous automatic choice can be reused");
        check(!RaceMenuImport.TryReuseRace(automatic.Scene,checkpoint with{SuggestedRaceId=null},out _),"automatic choice becoming ambiguous requires new selection");
        var restored=RaceMenuImport.Load(slot,data,context:new ImportContext{SelectedRaceId=basis.Id,SelectRace=_=>throw new InvalidOperationException("unexpected prompt")});
        check(restored.Scene.SelectedRaceId==basis.Id,"saved explicit race bypasses checkpoint dialog");
        stages.Clear();bool changed=false;
        try{RaceMenuImport.Load(slot,data,context:new ImportContext{Progress=new InlineRaceProgress(stages),SelectRace=_=>{File.AppendAllText(slot," ");return basis.Id;}});}
        catch(IOException){changed=true;}
        finally{File.WriteAllText(slot,slotJson);}
        check(changed&&!stages.Contains("parts"),"preset mutation while dialog is open invalidates pending import");

        // A missing authored HDPT might invoke a runtime adapter that reads DDS/INI.
        // It must not run on a cancelled preflight, and must run once after acceptance.
        var adapter=new RaceCheckpointAdapter();HeadPartAdapters.Register(adapter);
        string generatedSlot=Path.Combine(data,"generated-checkpoint.jslot");
        File.WriteAllText(generatedSlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"RacePolicy.esp|821"},{"formIdentifier":"RacePolicy.esp|999"}]}""");
        bool generatedCancelled=false;
        try{RaceMenuImport.Load(generatedSlot,data,context:new ImportContext{SelectRace=_=>{check(adapter.Calls==0,"generated resource adapter not called before dialog");return null;}});}
        catch(OperationCanceledException){generatedCancelled=true;}
        check(generatedCancelled&&adapter.Calls==0,"cancelled preflight does not resolve generated resources");
        RaceMenuImport.Load(generatedSlot,data,context:new ImportContext{SelectRace=_=>{check(adapter.Calls==0,"generated resources still deferred at acceptance");return basis.Id;}});
        check(adapter.Calls==1,"confirmed preflight resolves generated resource once");

        string registrations=Path.Combine(data,"meshes","actors","character","facegenmorphs",plugin);
        Directory.CreateDirectory(Path.Combine(registrations,"sliders"));
        File.WriteAllText(Path.Combine(registrations,"races.ini"),"TestRace = sliders/base.ini, sliders/base2.ini\nOtherRace = sliders/other.ini\nTestRaceVampire = sliders/variant.ini");
        void Sliders(string name,string body)=>File.WriteAllText(Path.Combine(registrations,"sliders",name+".ini"),"[Female]\n"+body);
        Sliders("base","Common=0, Slider, Lower, Shared\nDifferent=0, Slider, None, BaseOnly\nSameValue=0, Slider, Left, Up\n[Male]\nCommon=0, Slider, MaleLower, MaleUpper");
        Sliders("base2","SameValue=0, Slider, OtherLeft, UP");
        Sliders("other","Common=0, Slider, OtherLower, shared\nDifferent=0, Slider, None, OtherOnly");
        Sliders("variant","Common=0, Slider, None, VampireOnly");
        var values=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase){{"Common",.5},{"Different",.5},{"SameValue",.5}};
        var registration=new RaceMenuRegistrations(resources,notes);
        var selected=registration.LoadForCandidates([plugin],[],"female",values,[basis.Text("EDID")]);
        check(selected.Count==3&&selected["Common"].Target(.5)=="Shared"&&selected["SameValue"].Target(.5)!.Equals("Up",StringComparison.OrdinalIgnoreCase),"variant declaration isolated and unused conflicting slider side does not suppress saved value");
        var male=registration.LoadForCandidates([plugin],[],"male",values,[basis.Text("EDID")]);
        check(male.Count==1&&male["Common"].Target(.5)=="MaleUpper","male slider mapping uses independent gender section");
        var several=registration.LoadForCandidates([plugin],[],"female",values,[basis.Text("EDID"),other.Text("EDID")]);
        check(several.Count==1&&several.ContainsKey("Common"),"multiple ordinary races keep only common evaluated saved mappings");
        var negative=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase){{"SameValue",-.5}};
        check(!registration.LoadForCandidates([plugin],[],"female",negative,[basis.Text("EDID")]).ContainsKey("SameValue"),"actually conflicting selected side is not guessed");
        check(registration.LoadForCandidates([plugin],[],"unknown",values,[basis.Text("EDID")]).Count==0,"unknown gender does not borrow a gender-specific slider");
        File.WriteAllText(Path.Combine(registrations,"morphs.ini"),"extension = actors/base.tri, test/extension.tri");
        var noCustom=new RaceMenuRegistrations(resources,notes);
        noCustom.LoadForCandidates([plugin],[],"female",new Dictionary<string,double>(),[basis.Text("EDID")]);
        check(noCustom.Extensions("actors/base.tri").Single().Logical.EndsWith("test/extension.tri",StringComparison.OrdinalIgnoreCase),"declared extensions remain available without saved custom sliders");

        string headparts=Path.Combine(data,"SKSE","Plugins","ErinRace","Headpart");
        Directory.CreateDirectory(headparts);
        File.WriteAllText(Path.Combine(headparts,"eyes.ini"),"Type=Eyes\n[Meshes]\nF_Meshes=FaceParts/3DEyes.nif\nF_Expression=FaceParts/3DEyes.tri\n[Textures]\nFolder=Erin/NewColors\nSubFolder=true\n");
        string colors=Path.Combine(data,"textures","actors","Erin","NewColors");
        Directory.CreateDirectory(colors);
        // This test only exercises logical path resolution. DDS decoding is covered elsewhere.
        File.WriteAllBytes(Path.Combine(colors,"GF2 Cheyanne Eye.dds"),[0]);
        var savedEye=GeneratedHeadParts.ResolvePresetChoice(2,"ErinEyesF_eyes.ini_OldColors_GF2 Cheyanne Eye","female",resources,notes);
        check(savedEye.Count==1&&savedEye[0].Text("DSDF").EndsWith("NewColors/GF2 Cheyanne Eye.dds",StringComparison.OrdinalIgnoreCase),"saved eye with spaces resolves unique relocated DDS inside declared root without Export");
        Directory.CreateDirectory(Path.Combine(colors,"duplicate"));
        File.WriteAllBytes(Path.Combine(colors,"duplicate","GF2 Cheyanne Eye.dds"),[0]);
        check(GeneratedHeadParts.ResolvePresetChoice(2,"ErinEyesF_eyes.ini_OldColors_GF2 Cheyanne Eye","female",resources,notes).Count==0,"ambiguous relocated eye is not automatically substituted");
        var direct=GeneratedHeadParts.ResolvePresetChoice(2,"ErinEyesF_eyes.ini_NewColors_GF2 Cheyanne Eye","female",resources,notes);
        check(direct.Count==1&&direct[0].Text("DSDF").EndsWith("NewColors/GF2 Cheyanne Eye.dds",StringComparison.OrdinalIgnoreCase),"exact saved eye beats relocated duplicate");
        check(ErinExpressionSet.VariantPath("actors/Erin/FaceParts/EyeBase.tri",null)==null&&
            ErinExpressionSet.VariantPath("actors/Erin/FaceParts/EyeBase.tri","_BigEyes")=="actors/Erin/FaceParts/EyeBase_BigEyes.tri","expression variant uses literal configured suffix");
    }
}

using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class ProductionCardTests
    {
        static int checks;
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Production costs: "+message);
            checks++;
        }

        internal static void Run()
        {
            var b=new Book("per-stage",1);
            b.Opening(A.Cash,200);
            const string job="test/batch";
            var wood=new Part("pool/wood","wood",1,2,A.Raw);
            var water=new Part("item/4/water","water");
            var meter=new Part("power/3","cell",2,1,A.Energy);
            var main=new Part("item/50/kit","kit",1,8);
            var left=new Part("pool/fibre","fibre",2,1,A.Raw);
            var spare=new Part("pool/pad","pad",1,2,A.Raw);
            b.Buy("wood",6,wood);
            b.Gift("free",water);
            b.Buy("charge",4,meter);
            b.Buy("pads",12,spare);
            Check(b.RecipeInputs(job,new[]{wood,water},new[]{meter}),"meter and feed");
            var supply=ProductionCard.Read(b.Journal[b.Journal.Count-1]);
            Check(supply.Phase=="batchFeed" && supply.Total==6 && supply.Parts[0].Amount==6 &&
                supply.Parts[1].Amount==0 && supply.Parts[1].Units=="×1","known free input");
            b.CraftStart(b.Id("machine.start"),job,Array.Empty<Part>(),new[]{new UseShare(spare,4,1,0)},false);
            supply=ProductionCard.Read(b.Journal.Last());
            Check(supply.Parts.Single().Units=="×1/4" && supply.Total==3,"one wear share");
            b.Power("metered",job,2);
            b.Power("flat",null,5);
            Check(ProductionCard.Read(b.Journal.Last())==null,"fixed fee is not a product");
            b.Close(1,b.Cash);
            string saved=Storage.Encode(b,null,null);
            for(int i=0;i<50;i++) b.Post(b.Id("unrelated"),A.Expense,A.Payable,1);
            int release=b.Journal.Count;
            b.Finish(b.Id("made"),job,main,left);
            ProductionCard Read(int i)=>ProductionCard.Read(b.Journal[i]);
            var finished=Read(release);
            var stages=finished.Inputs(b,release);
            Check(finished.Output && finished.Estimated && finished.Total==15 && finished.Parts[0].Amount==12 &&
                finished.Parts[1].Amount==3 && finished.Parts[1].Units=="×2","BASE-weighted actual cost");
            Check(stages.Count==4 && stages[0].Card.Phase=="batchPower" &&
                stages[1].Card.Phase=="batchFeed" && stages[2].Card.Total==3 &&
                stages[3].Card.Phase=="batchPower" && stages.Sum(s=>s.Card.Total)==finished.Total,
                "earlier material and power under indexed lookup");
            b.Gift("again",water);
            b.Start(b.Id("machine.start"),job,water);
            int reused=b.Journal.Count;
            b.Finish(b.Id("made"),job,new Part("again","kit"));
            Check(Read(reused).Inputs(b,reused).Single().Index==reused-1 && Read(reused).Total==0 &&
                Read(release).Inputs(b,release).Count==4,"reused batch number stays isolated");
            b=Storage.Decode(saved,b.Run,null);
            int branch=b.Journal.Count;
            b.Finish(b.Id("made"),job,left);
            Check(Read(branch).Inputs(b,branch).Count==4 && Read(branch).Parts.Count==1 &&
                Read(branch).Parts[0].Amount==15,"restored branch uses its own output");
            b.Finish(b.Id("guess"),"lost",main,new Part("unknown","test"));
            var unknown=Read(branch+1);
            Check(unknown.Phase=="batchBase" && unknown.Estimated && unknown.Missing &&
                unknown.Total==8 && unknown.Parts[0].Amount==8 && !unknown.Parts[1].Amount.HasValue &&
                unknown.Inputs(b,branch+1)==null,"unknown input uses output estimates, not free guessing");
            b.Finish(b.Id("guess"),"lost",new Part("missing","test"));
            Check(!Read(branch+2).Priced,"zero unknown BASE has no known cost");
            b.Buy("fresh",19,wood);
            b.Start(b.Id("machine.start"),"partial",wood,new Part("unknown-consumed","x"));
            var partial=Read(b.Journal.Count-1);
            Check(partial.Missing && partial.Parts[0].Amount==19 && !partial.Parts[1].Amount.HasValue,
                "known partial materials and unknown balance");
            b.Finish(b.Id("partial.finish"),"partial",new Part("partial-output","y"));
            Check(Read(b.Journal.Count-1).Inputs(b,b.Journal.Count-1)==null,"missing input is not certified");
            var bottle=new Part("item/398/wine_bottle","wine_bottle",1,100);
            b.Buy("bottle",6,bottle); b.Buy("water",22,water); b.Buy("feed",15,wood);
            b.BottleInputs(b.Id("wine.water"),bottle,new[]{water},false);
            b.BottleInputs(b.Id("wine.start"),bottle,new[]{wood},true);
            int poured=b.Journal.Count;
            b.Finish(b.Id("wine.finish")+"/bloomberry",bottle.Key,bottle);
            var old=Read(poured).Inputs(b,poured).Single();
            Check(old.Index==poured-1 && old.Card.Parts.Single(p=>p.Key==bottle.Key).Amount==28 &&
                old.Card.Parts.Single(p=>p.Key==wood.Key).Amount==15 &&
                old.Card.Total==43 && Read(poured).Total==43,"wine bottle contribution once, including water");
            b.Buy("more",8,wood);
            b.Start(b.Id("one"),"discard",wood);
            int discard=b.Journal.Count;
            b.Finish(b.Id("discard"),"discard");
            Check(Read(discard).Discarded && Read(discard).Total==8 &&
                Read(discard).Inputs(b,discard).Count==1,"confirmed waste has no product");
            var carry=new Entry{Kind=Kind.Start,Id="other#1",Item="newJob ← recycle/m ×1 · pool/wood ×1",InternalCost=4};
            carry.Lines.Add(new Line{Debit=A.Wip,Credit=A.Raw,Amount=5,Item=wood.Key});
            var split=ProductionCard.Read(carry);
            Check(split.Total==9 && split.Parts.Count==3 && !split.Parts[0].Amount.HasValue &&
                split.Parts[1].Amount==5 && split.Parts[2].Amount==4,"untagged internal amount kept separate");
            b.Buy("gap-stock",8,wood);
            b.Start(b.Id("start"),"machinery",wood);
            b.ResumeAfterGap(10);
            b.Import(new Part("machinery","machine",1,1,A.Wip),8);
            int gap=b.Journal.Count;
            b.Finish(b.Id("finish"),"machinery",new Part("obj","thing"));
            Check(Read(gap).Total==8 && Read(gap).Inputs(b,gap)==null,"no cross-gap inputs on coincident amount");
            b.Import(new Part("zero-job","machine",1,1,A.Wip),0);
            b.Power("current","zero-job",2);
            int first=b.Journal.Count;
            b.Finish(b.Id("finish"),"zero-job",new Part("obj2","thing"));
            Check(Read(first).Total==2 && Read(first).Inputs(b,first)==null,"power alone cannot reconstruct imported batch");
            Console.WriteLine("Production costs: "+checks+" stage, split, source and rollback checks passed.");
        }
    }
}

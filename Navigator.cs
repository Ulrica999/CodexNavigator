using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Collections;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Forms;
using Rect = System.Windows.Rect;

internal sealed partial class Navigator : Form
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WindowBounds b);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flag);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    struct WindowBounds { public int L,T,R,B; }
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Label status = new Label();
    readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();
    IntPtr host;
    int idleTicks; bool busy, expanded;
    string identity = "";
    List<Turn> catalog = new List<Turn>();
    sealed class Turn
    {
        public string Prompt="", Answer="", Key="";
        public AutomationElement First, Last, Reply; public double Position=-1;
        public override string ToString() { return Prompt.Replace("\r"," ").Replace("\n"," "); }
    }
    sealed class Page
    {
        public string Title;
        public AutomationElement Doc, Region;
        public Rect View;
        public List<Turn> Turns = new List<Turn>();
    }
    static bool IsHost(IntPtr h)
    {
        if(h==IntPtr.Zero) return false;
        int pid; GetWindowThreadProcessId(h,out pid);
        try { string n=Process.GetProcessById(pid).ProcessName; return n.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)||n.Equals("Codex",StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
    static AutomationElement Find(AutomationElement root, AutomationProperty prop, object value)
    {
        return root.FindFirst(TreeScope.Descendants,new PropertyCondition(prop,value));
    }
    static bool Is(string text, params string[] labels) { return labels.Contains(text,StringComparer.OrdinalIgnoreCase); }
    static Page Read(IntPtr h)
    {
        if(!IsWindow(h)||IsIconic(h)) throw new Exception("请先展开桌面会话窗口。");
        var root=AutomationElement.FromHandle(h);
        var doc=Find(root,AutomationElement.AutomationIdProperty,"RootWebArea")??Find(root,AutomationElement.ControlTypeProperty,ControlType.Document);
        if(doc==null) throw new Exception("当前窗口没有可读取的会话文档。");
        var region=Find(doc,AutomationElement.NameProperty,"对话")??Find(doc,AutomationElement.NameProperty,"Conversation");
        if(region==null) throw new Exception("未识别当前视图的对话区域。");
        var page=new Page {Title=doc.Current.Name,Doc=doc,Region=region,View=Rect.Intersect(region.Current.BoundingRectangle,doc.Current.BoundingRectangle)};
        var cache=new CacheRequest();
        cache.Add(AutomationElement.NameProperty);cache.Add(AutomationElement.ControlTypeProperty);
        AutomationElementCollection nodes;
        using(cache.Activate()) nodes=region.FindAll(TreeScope.Descendants,Condition.TrueCondition);
        var pieces=new List<string>(); Turn turn=null; bool user=false,assistant=false,final=false;
        Action finish=delegate {
            if(turn==null) return;
            if(user) turn.Prompt=String.Join("\n",pieces);
            if(turn.Prompt.Length>0) { if(!final)turn.Answer=""; turn.Key=turn.Prompt+"\u001f"+turn.Answer;page.Turns.Add(turn); }
        };
        foreach(AutomationElement el in nodes)
        {
            var cur=el.Cached; string name=cur.Name??""; var type=cur.ControlType;
            if(type==ControlType.Text && Is(name,"你说：","你说:","You said:","You said"))
            { finish();turn=new Turn();pieces.Clear();user=true;assistant=false;final=false;continue; }
            if(turn==null) continue;
            if(user && ((type==ControlType.Button && Is(name,"复制消息","Copy message")) ||
               (type==ControlType.Text && Is(name,"ChatGPT 说：","ChatGPT said:","ChatGPT said"))))
            { turn.Prompt=String.Join("\n",pieces);user=false; }
            if(type==ControlType.Text && Is(name,"ChatGPT 说：","ChatGPT said:","ChatGPT said"))
            { assistant=true;final=false;turn.Reply=null;turn.Answer="";continue; }
            if(user && type==ControlType.Text && name.Trim().Length>0){pieces.Add(name.Trim());if(turn.First==null)turn.First=el;turn.Last=el;}
            if(assistant && !final && (type==ControlType.StatusBar || type==ControlType.Button && (name.StartsWith("思考了") || name.StartsWith("Thought for")))){turn.Reply=null;turn.Answer="";}
            if(assistant && !final && type==ControlType.Text && name.Trim().Length>0 && turn.Reply==null)
            { turn.Reply=el;turn.Answer=name.Trim(); }
            if(assistant && type==ControlType.Button && Is(name,"复制","Copy") && turn.Reply!=null) final=true;
        }
        finish();
        return page;
    }
    static Point Center(Rect r){return new Point((int)(r.X+r.Width/2),(int)(r.Y+r.Height/2));}
    static bool VerifyVisible(IntPtr h, Page p, Turn t)
    {
        if(t.First==null) return false;
        var r=t.First.Current.BoundingRectangle;
        if(r.IsEmpty||r.Width<=0||r.Height<=0||p.View.IsEmpty||!p.View.Contains(r.X+Math.Min(5,r.Width/2),r.Y+Math.Min(6,r.Height/2))) return false;
        var point=new Point((int)(r.X+Math.Min(6,r.Width/2)),(int)(r.Y+Math.Min(6,r.Height/2)));
        if(GetAncestor(WindowFromPoint(point),2)!=h) return false;
        var hit=AutomationElement.FromPoint(new System.Windows.Point(point.X,point.Y));
        for(int i=0;hit!=null && i<8;i++,hit=TreeWalker.RawViewWalker.GetParent(hit))
            if(Automation.Compare(hit,t.First)) return true;
        // Chromium may hit-test the containing document. Verify the first line's actual text range.
        object tp;
        if(p.Doc.TryGetCurrentPattern(TextPattern.Pattern,out tp))
        {
            var pattern=(TextPattern)tp;
            try {
            var target=pattern.RangeFromChild(t.First);
            foreach(var v in pattern.GetVisibleRanges())
                if(v.CompareEndpoints(TextPatternRangeEndpoint.Start,target,TextPatternRangeEndpoint.Start)<=0 &&
                   v.CompareEndpoints(TextPatternRangeEndpoint.End,target,TextPatternRangeEndpoint.Start)>0 &&
                   HitText(pattern,point,t.First.Current.Name)) return true;
            } catch(InvalidOperationException) {} catch(ArgumentException) {} catch(COMException) {}
        }
        return false;
    }
    static bool HitText(TextPattern pattern, Point pt,string expected)
    {
        var range=pattern.RangeFromPoint(new System.Windows.Point(pt.X,pt.Y));
        range.ExpandToEnclosingUnit(TextUnit.Line);
        string line=(range.GetText(500)??"").Trim();
        return line.Length>0 && (line.Contains(expected)||expected.StartsWith(line,StringComparison.Ordinal));
    }
    static ScrollPattern Pattern(AutomationElement el)
    {
        object value;
        if(el!=null && el.TryGetCurrentPattern(ScrollPattern.Pattern,out value)){
            var sp=(ScrollPattern)value;if(sp.Current.VerticallyScrollable)return sp;
        }
        return null;
    }
    static AutomationElement Scroller(Page p)
    {
        // Prefer the scroll container surrounding the conversation, never a code block or sidebar.
        for(var e=p.Region;e!=null;e=TreeWalker.ControlViewWalker.GetParent(e)){
            if(Pattern(e)!=null)return e;
            if(Automation.Compare(e,p.Doc))break;
        }
        var first=p.Turns.FirstOrDefault(t=>t.First!=null);
        if(first!=null)for(var e=TreeWalker.ControlViewWalker.GetParent(first.First);e!=null;e=TreeWalker.ControlViewWalker.GetParent(e)){
            if(Pattern(e)!=null && e.Current.BoundingRectangle.Width>p.View.Width*.55)return e;
            if(Automation.Compare(e,p.Region))break;
        }
        return null;
    }
    static void Guard(IntPtr h)
    {
        if(GetForegroundWindow()!=h)throw new Exception("会话窗口失去焦点，操作已停止。");
    }
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,int data,UIntPtr extra);
    static void Wheel(IntPtr h,Page p,int direction,int units=480)
    {
        Guard(h);
        var r=p.View;if(r.IsEmpty)throw new Exception("无法确定正文可视区域。");
        var pt=Center(r);
        if(GetAncestor(WindowFromPoint(pt),2)!=h)throw new Exception("聊天正文被其他窗口遮挡。");
        var old=Cursor.Position;Cursor.Position=pt;
        try{Guard(h);mouse_event(0x0800,0,0,direction*units,UIntPtr.Zero);}
        finally{if(Cursor.Position==pt)Cursor.Position=old;}
        Thread.Sleep(240);
    }
    static double Percent(Page p){var sp=Pattern(Scroller(p));return sp==null?-1:sp.Current.VerticalScrollPercent;}
    static void Step(IntPtr h,Page p,int direction)
    {
        Guard(h);var sp=Pattern(Scroller(p));
        if(sp==null){Wheel(h,p,direction);return;}
        var v=sp.Current;double step=70*v.VerticalViewSize/Math.Max(.1,100-v.VerticalViewSize);
        sp.SetScrollPercent(ScrollPattern.NoScroll,Math.Max(0,Math.Min(100,v.VerticalScrollPercent-direction*step)));
        Thread.Sleep(140);
    }
    static bool NativeFind(IntPtr h,string phrase)
    {
        // Send text only to an explicitly identified search edit in this window.
        var m=System.Text.RegularExpressions.Regex.Match(phrase,@"[\p{L}\p{N}][\p{L}\p{N} ]{4,60}");
        if(!m.Success)return false;
        Guard(h);SendKeys.SendWait("^f");Thread.Sleep(180);Guard(h);
        var focus=AutomationElement.FocusedElement;
        if(focus==null||focus.Current.ControlType!=ControlType.Edit ||
           !System.Text.RegularExpressions.Regex.IsMatch(focus.Current.Name??"","搜索聊天|查找聊天|Search chat|Find in chat",System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
            SendKeys.SendWait("{ESC}");return false;
        }
        Guard(h);SendKeys.SendWait("^a");SendKeys.SendWait(m.Value);Thread.Sleep(250);
        Guard(h);SendKeys.SendWait("{ENTER}");Thread.Sleep(300);Guard(h);SendKeys.SendWait("{ESC}");return true;
    }
    static void Aim(Page page,Turn t)
    {
        object tp;
        try { if(page.Doc.TryGetCurrentPattern(TextPattern.Pattern,out tp))
        { var range=((TextPattern)tp).RangeFromChild(t.First); range.ScrollIntoView(true);return; } }
        catch(InvalidOperationException) {} catch(ArgumentException) {} catch(COMException) {}
        if(t.First.TryGetCurrentPattern(ScrollItemPattern.Pattern,out tp)) ((ScrollItemPattern)tp).ScrollIntoView();
    }
    static string Signature(Page p)
    {
        return String.Join("|",p.Turns.Where(t=>t.First!=null).Select(t=>t.Key.GetHashCode()+"/"+Math.Round(t.First.Current.BoundingRectangle.Top)));
    }
    static Page Same(IntPtr h,string title)
    {var p=Read(h);if(p.Title!=title)throw new Exception("会话已切换，目录将自动更新。");return p;}
    static void Activate(IntPtr h)
    {SetForegroundWindow(h);Thread.Sleep(100);if(GetForegroundWindow()!=h)throw new Exception("请先点击 Codex 窗口，再重试。");}
    static bool GoodLanding(IntPtr h,Page p,Turn t)
    {
        if(!VerifyVisible(h,p,t))return false;
        var sc=Scroller(p);
        var view=sc==null?p.View:Rect.Intersect(sc.Current.BoundingRectangle,p.View);
        if(view.IsEmpty)return false;
        var box=PromptBounds(t,view);var area=ReadingArea(p,view);
        var sp=Pattern(sc);double pct=sp==null?-1:sp.Current.VerticalScrollPercent;
        if(FitsLanding(box,area,pct))return true;
        // At a physical scroll limit there may be no room for the preferred
        // margin. Relax only the margin and hit-test both ends of the message.
        bool top=pct>=0 && pct<.001 && box.Top<LandingTop(box,area);
        bool bottom=pct>=99.999 && box.Top>LandingTop(box,area);
        if(pct<0 && p.Turns.Count>0){
            var a=p.Turns[0].First;var z=p.Turns[p.Turns.Count-1].Last;
            if(a!=null && z!=null && view.Contains(a.Current.BoundingRectangle) && view.Contains(z.Current.BoundingRectangle))top=true;
        }
        return (top||bottom) && !box.IsEmpty && box.Top>=view.Top-1 &&
               box.Bottom<=view.Bottom+1 && TextEdgeVisible(h,t.First,false) && TextEdgeVisible(h,t.Last,true);
    }
    static bool TextEdgeVisible(IntPtr h,AutomationElement el,bool end){
        if(el==null)return false;var r=el.Current.BoundingRectangle;if(r.IsEmpty || r.Height<2 || r.Width<2)return false;
        var pt=new Point((int)(r.Left+Math.Min(5,r.Width/2)),(int)(end?r.Bottom-2:r.Top+2));
        if(GetAncestor(WindowFromPoint(pt),2)!=h)return false;
        var hit=AutomationElement.FromPoint(new System.Windows.Point(pt.X,pt.Y));
        for(int i=0;hit!=null && i<8;i++,hit=TreeWalker.RawViewWalker.GetParent(hit))
            if(Automation.Compare(hit,el))return true;
        return false;
    }
    static Rect PromptBounds(Turn t,Rect view){
        var first=t.First.Current.BoundingRectangle;var box=first;
        if(t.Last!=null){var last=t.Last.Current.BoundingRectangle;if(!last.IsEmpty)box.Union(last);}
        if(box.IsEmpty)return box;
        // Use the nearest tight wrapper that includes the top and bottom text.
        // Reject containers that also enclose a response or the entire thread.
        var node=t.First;
        for(int i=0;i<5;i++){
            node=TreeWalker.RawViewWalker.GetParent(node);if(node==null)break;
            var r=node.Current.BoundingRectangle;
            if(!r.IsEmpty && r.Contains(box) && box.Top-r.Top>=3 && box.Top-r.Top<=32 &&
               r.Bottom-box.Bottom>=2 && r.Bottom-box.Bottom<=36)return r;
        }
        box.Inflate(0,Math.Min(14,view.Height*.02));return box;
    }
    static Rect ReadingArea(Page p,Rect view){
        double top=view.Top,bottom=view.Bottom;
        var bars=p.Doc.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolBar));
        foreach(AutomationElement bar in bars){
            var r=Rect.Intersect(view,bar.Current.BoundingRectangle);
            if(r.IsEmpty || r.Width<view.Width*.45 || r.Height>view.Height*.24)continue;
            if(r.Top<=view.Top+5)top=Math.Max(top,r.Bottom);
            if(r.Bottom>=view.Bottom-5)bottom=Math.Min(bottom,r.Top);
        }
        // Some WebViews expose sticky chrome only as generic elements.
        if(top==view.Top)top+=Math.Min(76,view.Height*.10);
        if(bottom==view.Bottom)bottom-=Math.Min(84,view.Height*.12);
        return new Rect(view.Left,top,view.Width,Math.Max(1,bottom-top));
    }
    static double LandingTop(Rect box,Rect area){
        double spare=Math.Max(0,area.Height-box.Height);
        return area.Top+Math.Min(Math.Min(22,area.Height*.035),spare);
    }
    static bool FitsLanding(Rect box,Rect area,double percent){
        if(box.IsEmpty||area.IsEmpty)return false;
        bool atTop=percent>=0 && percent<.001,atEnd=percent>=99.999;
        double goal=LandingTop(box,area);
        bool highEnough=box.Top<=goal+Math.Max(14,area.Height*.065) || atEnd;
        return (box.Top>=goal-2 || atTop && box.Top>=area.Top-2) && highEnough &&
               (box.Height>area.Height || box.Bottom<=area.Bottom+2);
    }
    static string Norm(string text){return System.Text.RegularExpressions.Regex.Replace(text??"",@"\s+","");}
    static List<Turn> Match(Page p,Turn selected,List<Turn> known){
        var matches=p.Turns.Where(t=>Norm(t.Prompt)==Norm(selected.Prompt)).ToList();
        if(known.Count(t=>Norm(t.Prompt)==Norm(selected.Prompt))<=1)return matches;
        if(selected.Answer.Length>0 && known.Count(t=>t.Key==selected.Key)==1)
            return matches.Where(t=>t.Answer==selected.Answer).ToList();
        var offsets=Offsets(known,p.Turns);
        if(offsets.Count==1){int i=known.IndexOf(selected)-offsets[0];
            return i>=0 && i<p.Turns.Count?new List<Turn>{p.Turns[i]}:new List<Turn>();}
        throw new Exception("重复指令缺少相邻轮次可供区分。可在下方复制原文。");
    }
    static void Jump(IntPtr h,string title,Turn selected,List<Turn> known,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();Activate(h);bool triedFind=false,usedBookmark=false;string previous=null;int still=0;
        var clock=Stopwatch.StartNew();
        while(clock.Elapsed.TotalSeconds<14){
            cancel.ThrowIfCancellationRequested();Guard(h);var p=Same(h,title);var matches=Match(p,selected,known);
            if(matches.Count>1)throw new Exception("该问答在当前页面重复，无法唯一定位。");
            var target=matches.SingleOrDefault();
            if(target!=null && GoodLanding(h,p,target)){
                Thread.Sleep(180);var next=Same(h,title);
                var check=Match(next,selected,known);
                if(check.Count==1 && GoodLanding(h,next,check[0]))return;
                continue;
            }
            if(target==null && !triedFind){triedFind=true;try{if(IsHost(h) && NativeFind(h,selected.Prompt))continue;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}}
            var sc=Scroller(p);var sp=Pattern(sc);
            if(target==null){
                if(!usedBookmark && sp!=null && selected.Position>=0){
                    usedBookmark=true;sp.SetScrollPercent(-1,selected.Position);Thread.Sleep(200);continue;}
                int ix=known.IndexOf(selected);
                var seen=p.Turns.Select(t=>known.FindIndex(k=>Norm(k.Prompt)==Norm(t.Prompt))).Where(n=>n>=0).ToList();
                if(seen.Count==0)throw new Exception("当前视图与目录不对应，请点击「刷新目录」。");
                var align=Offsets(known,p.Turns);int direction=align.Count==1 && ix<align[0]?1:ix<seen.Min()?1:-1;Step(h,p,direction);continue;
            }
            if(!usedBookmark){usedBookmark=true;try{Aim(p,target);}catch(InvalidOperationException){}Thread.Sleep(180);continue;}
            var r=target.First.Current.BoundingRectangle;
            if(r.IsEmpty)throw new Exception("首行尚未渲染，请重新定位。");
            var view=sc==null?p.View:Rect.Intersect(p.View,sc.Current.BoundingRectangle);
            var box=PromptBounds(target,view);var area=ReadingArea(p,view);
            double delta=box.Top-LandingTop(box,area);
            var signature=Math.Round(r.Top).ToString();still=signature==previous?still+1:0;previous=signature;
            if(still>=3)throw new Exception("正文没有继续移动，未核对首段。");
            if(sp!=null && still==0){var v=sp.Current;
                double travel=view.Height*(100/Math.Max(.01,v.VerticalViewSize)-1);
                if(travel>1){sp.SetScrollPercent(-1,Math.Max(0,Math.Min(100,v.VerticalScrollPercent+100*delta/travel)));Thread.Sleep(180);continue;}}
            Wheel(h,p,delta<0?1:-1,Math.Abs(delta)>220?480:Math.Abs(delta)>80?120:30);
        }
        throw new Exception("定位超时，未核对首段。");
    }
    static bool Compatible(Turn a,Turn b){return a.Prompt==b.Prompt && (a.Answer==b.Answer||a.Answer.Length==0||b.Answer.Length==0);}
    static bool Append(List<Turn> all,List<Turn> block,double position)
    {
        if(block.Count==0)return true;
        foreach(var t in block)t.Position=position;
        if(all.Count==0){all.AddRange(block);return true;}
        for(int start=0;start<all.Count;start++){
            int n=Math.Min(all.Count-start,block.Count);
            if(!Enumerable.Range(0,n).All(i=>Compatible(all[start+i],block[i])))continue;
            // Contained windows also update answers that completed during scanning.
            for(int i=0;i<n;i++)if(all[start+i].Answer.Length==0 && block[i].Answer.Length>0)all[start+i]=block[i];
            all.AddRange(block.Skip(n));return true;
        }
        return false;
    }
    sealed class IndexResult { public List<Turn> Turns=new List<Turn>(); public bool Complete; public bool Restored; }
    static IndexResult Index(IntPtr h,Page initial,Action<int> progress)
    {
        Activate(h);var result=new IndexResult();var p=initial;string title=p.Title;
        var initialPosition=Percent(p);var initialTurn=p.Turns.FirstOrDefault(t=>VerifyVisible(h,p,t));
        var clock=Stopwatch.StartNew();bool top=false,bottom=false;string last=null;int still=0;
        try{
            var sp=Pattern(Scroller(p));
            if(sp!=null){sp.SetScrollPercent(-1,0);Thread.Sleep(200);p=Same(h,title);}
            while(clock.Elapsed.TotalSeconds<75){
                Guard(h);double pos=Percent(p);
                if(pos>=0 && pos<.02){top=true;break;}
                string sig=Signature(p);still=last==sig?still+1:0;last=sig;
                if(still>=3)break;
                Step(h,p,1);p=Same(h,title);
            }
            last=null;still=0;bool contiguous=true;
            while(clock.Elapsed.TotalSeconds<150){
                Guard(h);double pos=Percent(p);
                contiguous=Append(result.Turns,p.Turns,pos)&&contiguous;
                progress(result.Turns.Count);
                string sig=Signature(p);still=last==sig?still+1:0;last=sig;
                if(pos>=99.98 && still>=2){bottom=true;break;}
                if(still>=4)break;
                Step(h,p,-1);p=Same(h,title);
            }
            result.Complete=top&&bottom&&contiguous;
        }finally{
            if(GetForegroundWindow()==h){
                var end=Same(h,title);var scroll=Pattern(Scroller(end));
                if(scroll!=null && initialPosition>=0){scroll.SetScrollPercent(-1,initialPosition);Thread.Sleep(150);result.Restored=Math.Abs(Percent(Same(h,title))-initialPosition)<1;}
                else if(initialTurn!=null && result.Turns.Any(t=>t.Key==initialTurn.Key)){
                    try{Jump(h,title,result.Turns.First(t=>t.Key==initialTurn.Key),result.Turns,CancellationToken.None);result.Restored=true;}catch{}
                }
            }
        }
        if(result.Turns.Count==0)result.Turns=initial.Turns;
        return result;
    }
    // Each candidate must match the ordered visible prompts as well as the title.
    static List<int> Offsets(List<Turn> full,List<Turn> visible){
        var result=new List<int>();if(visible.Count==0)return result;
        var a=full.Select(t=>Norm(t.Prompt)).ToArray();var b=visible.Select(t=>Norm(t.Prompt)).ToArray();
        for(int i=0;i+b.Length<=a.Length;i++){
            int j=0;while(j<b.Length && a[i+j]==b[j])j++;
            if(j==b.Length)result.Add(i);
        }return result;
    }
    sealed class History {public string Title,Source,Id;public List<Turn> Turns=new List<Turn>();}
    readonly List<History> imported=new List<History>(), scanned=new List<History>();
    static IDictionary<string,object> Dict(object x){return x as IDictionary<string,object>;}
    static object Field(object x,string k){var d=Dict(x);object value;return d!=null && d.TryGetValue(k,out value)?value:null;}
    static string Str(object x,string k){return Field(x,k) as string??"";}
    static IEnumerable<object> Rows(object value){return value as object[]??new object[0];}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue,RecursionLimit=512};}
    static Turn FromPrompt(string p){return new Turn{Prompt=p,Key=p+"\u001f"};}
    static List<History> Export(string path){
        var json=Json();var data=json.DeserializeObject(File.ReadAllText(path,Encoding.UTF8));var list=new List<History>();
        foreach(var c in Rows(data)){
            var mapping=Dict(Field(c,"mapping"));if(mapping==null)continue;
            var id=Str(c,"current_node");var seen=new HashSet<string>();var turns=new List<Turn>();
            while(id.Length>0 && seen.Add(id)){
                object node;if(!mapping.TryGetValue(id,out node))throw new InvalidDataException("导出的会话分支不完整。");
                var msg=Field(node,"message");
                if(Str(Field(msg,"author"),"role")=="user" && !Object.Equals(Field(Field(msg,"metadata"),"is_visually_hidden_from_conversation"),true)){
                    var parts=Rows(Field(Field(msg,"content"),"parts")).Select(x=>x as string??Str(x,"text"));
                    string text=String.Join("\n",parts.Where(x=>x.Length>0));if(text.Trim().Length>0)turns.Add(FromPrompt(text));
                }
                id=Str(node,"parent");
            }
            turns.Reverse();if(turns.Count>0)list.Add(new History{Title=Str(c,"title"),Id=Str(c,"id"),Source="导出快照",Turns=turns});
        }return list;
    }
    static IEnumerable<History> Local(string title){
        var home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        var index=Path.Combine(home,"session_index.jsonl");if(!File.Exists(index))return new List<History>();
        var json=Json();var ids=new Dictionary<string,string>();
        foreach(var line in File.ReadLines(index)){try{var row=json.DeserializeObject(line);ids[Str(row,"id")]=Str(row,"thread_name");}catch(ArgumentException){}}
        var result=new List<History>();
        foreach(var entry in ids.Where(x=>x.Value==title)){
            Guid guid;if(!Guid.TryParseExact(entry.Key,"D",out guid))continue;
            foreach(string sub in new[]{"sessions","archived_sessions"}){
                string dir=Path.Combine(home,sub);if(!Directory.Exists(dir))continue;
                foreach(var file in Directory.EnumerateFiles(dir,"rollout-*-"+guid.ToString("D")+".jsonl",SearchOption.AllDirectories)){
                    var events=new List<Turn>();var items=new List<Turn>();
                    using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                    using(var reader=new StreamReader(fs)){
                        string line;while((line=reader.ReadLine())!=null){object row;
                            try{row=json.DeserializeObject(line);}catch(ArgumentException){continue;}
                            var payload=Field(row,"payload");var type=Str(payload,"type");
                            if(Str(row,"type")=="event_msg" && type=="user_message"){
                                string p=Str(payload,"message");if(p.Trim().Length>0)events.Add(FromPrompt(p));}
                            if(Str(row,"type")=="response_item" && type=="message" && Str(payload,"role")=="user"){
                                string p=String.Join("\n",Rows(Field(payload,"content")).Where(x=>Str(x,"type")=="input_text").Select(x=>Str(x,"text")));
                                if(p.Trim().Length>0 && !p.TrimStart().StartsWith("<"))items.Add(FromPrompt(p));}
                        }
                    }
                    result.Add(new History{Title=title,Id=guid.ToString("D"),Source="本地会话",Turns=events.Count>0?events:items});
                }
            }
        }return result;
    }
    static History Resolve(IEnumerable<History> choices,Page p){
        var matches=choices.Where(x=>x.Title==p.Title && Offsets(x.Turns,p.Turns).Count>0).ToList();
        return matches.Count==1?matches[0]:null;
    }
    static string CacheFolder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexNavigator","catalogs");}}
    static string Hash(string text){using(var sha=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");}
    static void SaveSnapshot(History data){
        if(data.Turns.Count==0)return;
        Directory.CreateDirectory(CacheFolder);
        var dest=Path.Combine(CacheFolder,Hash(data.Title)+"-"+Hash(data.Turns[0].Prompt)+".idx");
        var raw=Encoding.UTF8.GetBytes(Json().Serialize(new {id=data.Id,prompts=data.Turns.Select(t=>t.Prompt).ToArray()}));
        var bytes=System.Security.Cryptography.ProtectedData.Protect(raw,null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
        if(File.Exists(dest)){var existing=Snapshots(data.Title);if(existing.Any(x=>x.Turns.Count>=data.Turns.Count && Offsets(x.Turns,data.Turns).Count>0))return;}
        var tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllBytes(tmp,bytes);if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static List<History> Snapshots(string title){
        var data=new List<History>();if(!Directory.Exists(CacheFolder))return data;
        foreach(var file in Directory.GetFiles(CacheFolder,Hash(title)+"-*.idx")){
            try{
                var bytes=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(file),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
                var record=Json().DeserializeObject(Encoding.UTF8.GetString(bytes));
                var turns=Rows(Field(record,"prompts")??record).OfType<string>().Select(FromPrompt).ToList();
                data.Add(new History{Title=title,Id=Str(record,"id"),Source="已保存的指令快照",Turns=turns});
            }catch(System.Security.Cryptography.CryptographicException){}catch(IOException){}catch(ArgumentException){}
        }return data;
    }
    async Task Import(){
        if(busy)return;
        using(var dialog=new OpenFileDialog{Filter="聊天导出 (conversations*.json)|conversations*.json|JSON (*.json)|*.json"}){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;busy=true;
            try{var path=dialog.FileName;status.Text="正在读取导出文件…";var data=await Task.Run(()=>Export(path));
                if(data.Count==0)throw new InvalidDataException("文件不含可识别的会话。");
                imported.Clear();imported.AddRange(data);}
            catch(Exception ex){status.Text=ex.Message;return;}finally{busy=false;}
        }
        await LoadPage(false);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    // Keep the host active for pointer actions in the floating palette.
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21 && IsHost(GetForegroundWindow()) && !search.RectangleToScreen(search.ClientRectangle).Contains(Cursor.Position)){m.Result=new IntPtr(3);return;}
        base.WndProc(ref m);
    }
    readonly List<int> marked=new List<int>();
    string folder="",threadId="";
    string[] keys=new string[0];
    int current=-1, pending=-1, generation;
    bool polling,localHistory;
    CancellationTokenSource navigation;
    string landing="";
    static string[] TurnKeys(List<Turn> turns){
        var counts=new Dictionary<string,int>();
        return turns.Select(t=>{
            var hash=Hash(Norm(t.Prompt));int n;counts.TryGetValue(hash,out n);
            counts[hash]=++n;return hash+"-"+n;
        }).ToArray();
    }
    void Buttons(){
        prev.Enabled=!busy && current>0;
        next.Enabled=!busy && current>=0 && current+1<catalog.Count;
        scan.Enabled=!busy;
    }
    void Render(int selection){
        var names=Directory.Exists(folder)?new HashSet<string>(Directory.GetFiles(folder,"*.star").Select(Path.GetFileNameWithoutExtension)):new HashSet<string>();
        marked.Clear();
        for(int i=0;i<catalog.Count;i++)if(names.Contains(keys[i]))marked.Add(i);
        Filter(selection);Buttons();
    }
    void ToggleStar(int i){
        if(i<0 || i>=keys.Length || folder.Length==0)return;
        try{
            Directory.CreateDirectory(folder);
            if(!localHistory && !File.Exists(Path.Combine(folder,keys[i]+".star")))SaveSnapshot(new History{Title=identity,Id=threadId,Turns=catalog});
            string path=Path.Combine(folder,keys[i]+".star");
            if(File.Exists(path))File.Delete(path);
            else using(File.Open(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite)){}
            Render(i);status.Text=marked.Contains(i)?"已收藏第 "+(i+1)+" 条指令。":"已取消收藏。";
        }catch(Exception ex){status.Text="收藏保存失败："+ex.Message;}
    }
    sealed class Position {public int Index=-1;public string Stamp="";}
    static Position Locate(Page page,List<Turn> known){
        var pos=new Position();
        var offsets=Offsets(known,page.Turns);if(offsets.Count!=1)return pos;
        var sc=Scroller(page);
        var view=sc==null?page.View:Rect.Intersect(page.View,sc.Current.BoundingRectangle);
        if(view.IsEmpty)return pos;
        var sp=Pattern(sc);
        double percent=sp==null?-1:sp.Current.VerticalScrollPercent;
        var stamp=new StringBuilder().Append(percent).Append("/").Append(view);
        int active=-1;
        for(int j=0;j<page.Turns.Count;j++){
            var el=page.Turns[j].First;if(el==null)continue;
            var r=el.Current.BoundingRectangle;if(r.IsEmpty || r.Height<=0)continue;
            stamp.Append("|").Append(j).Append("/").Append(Math.Round(r.Top));
            if(r.Top<=view.Top+Math.Min(100,view.Height*.22)+4)active=j;
            else if(active<0){active=j==0 && offsets[0]>0 && r.Top>view.Bottom?-1:j-1;break;}
        }
        pos.Stamp=stamp.ToString();
        pos.Index=Math.Max(0,Math.Min(known.Count-1,offsets[0]+active));
        if(percent>=99.98 && offsets[0]+page.Turns.Count==known.Count)pos.Index=known.Count-1;
        return pos;
    }
    void ApplyPosition(Position pos){
        if(landing.Length==0 || landing!=pos.Stamp){landing="";current=pos.Index;}
        Buttons();
    }
    async Task Flip(int direction){
        if(busy || pollingFlip)return;
        pollingFlip=true;
        int version=generation;
        try{var h=host;var title=identity;var turns=catalog;
            var pos=await Task.Run(()=>Locate(Same(h,title),turns));
            if(version!=generation || busy)return;
            ApplyPosition(pos);int i=current+direction;
            if(current>=0 && i>=0 && i<catalog.Count)await Navigate(i);
        }catch(Exception ex){status.Text=ex.Message;}finally{pollingFlip=false;}
    }
    bool pollingFlip;
    public Navigator()
    {
        BuildPalette();
        tray.Icon=Icon;tray.Text="Codex 指令目录";tray.Visible=true;
        tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)Recall();};
        tray.ContextMenuStrip=new ContextMenuStrip();tray.ContextMenuStrip.Items.Add("返回 Codex 窗口",null,delegate{Recall();});AddStartupOption();tray.ContextMenuStrip.Items.Add("导入聊天导出文件…",null,async delegate{await Import();});tray.ContextMenuStrip.Items.Add("退出指令目录",null,delegate { Close(); });
        FormClosed+=delegate {watch.Stop();hoverClock.Dispose();copyMenu.Dispose();bubble.Dispose();tips.Dispose();tray.Dispose();};
        watch.Interval=150;watch.Tick+=async delegate {
            if(!FollowWindow(GetForegroundWindow()) || busy || polling)return;
            if(!needsLoad && contentClock.ElapsedMilliseconds<1100)return;
            contentClock.Restart();polling=true;
            try{
                if(needsLoad || catalog.Count==0){
                    if(needsLoad || idleTicks++%4==0){needsLoad=false;await LoadPage(false);}return;
                }
                int version=generation;var h=host;var turns=catalog;
                var page=await Task.Run(()=>Read(h));
                if(version!=generation || busy)return;
                if(page.Title!=identity || Offsets(turns,page.Turns).Count==0){await LoadPage(false);return;}
                var pos=await Task.Run(()=>Locate(page,turns));
                if(version==generation && !busy)ApplyPosition(pos);
            }catch{if(!busy){current=-1;Buttons();}}finally{polling=false;}
        };watch.Start();
    }
    async Task LoadPage(bool scanHistory)
    {
        if(busy||host==IntPtr.Zero)return;busy=true;generation++;Buttons();try{
            var h=host;var p=await Task.Run(()=>Read(h));
            History data;string label;
            if(scanHistory){
                scan.Text="刷新中";status.Text="正在滚动读取本次对话…";
                var result=await Task.Run(()=>Index(h,p,count=>BeginInvoke((Action)(()=>status.Text="正在滚动补全，已读 "+count+" 条…"))));
                data=new History{Title=p.Title,Id=p.Title==identity?threadId:null,Source=result.Complete?"已核对两端":"已扫描部分",Turns=result.Turns};
                scanned.RemoveAll(x=>x.Title==p.Title && Offsets(x.Turns,p.Turns).Count>0);scanned.Add(data);if(result.Complete)await Task.Run(()=>SaveSnapshot(data));
            }else{
                var local=await Task.Run(()=>{try{return Resolve(Local(p.Title),p);}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}});
                var saved=await Task.Run(()=>Resolve(Snapshots(p.Title),p));
                var exported=Resolve(imported,p);
                var options=new[]{local,exported,Resolve(scanned,p),saved}.Where(x=>x!=null).OrderByDescending(x=>x.Turns.Count);
                data=options.FirstOrDefault();
                if(data!=null && String.IsNullOrEmpty(data.Id))data.Id=local!=null?local.Id:exported!=null?exported.Id:null;
                if(data==null)data=new History{Title=p.Title,Source="界面已加载部分",Turns=p.Turns};
            }
            if(identity!=p.Title){search.Clear();HideBubble();}
            label=data.Source;identity=p.Title;catalog=data.Turns;
            localHistory=data.Source=="本地会话";threadId=data.Id;string thread=threadId;
            if(String.IsNullOrEmpty(thread) && catalog.Count>0)thread=identity+"\u001f"+Norm(catalog[0].Prompt);
            folder=String.IsNullOrEmpty(thread)?"":Path.Combine(Path.GetDirectoryName(CacheFolder),"favorites",Hash(thread));
            keys=TurnKeys(catalog);landing="";current=Locate(p,catalog).Index;Render(-1);
            status.Text=label=="界面已加载部分" || label=="已扫描部分"?"已读 "+catalog.Count+" 条 · 可点击上方刷新目录":label+" · "+catalog.Count+" 条。";
        }catch(Exception ex){catalog=new List<Turn>();keys=new string[0];folder="";current=-1;Render(-1);status.Text=ex.Message;}
        finally{scan.Text="刷新目录";busy=false;Buttons();}
    }
    async Task Navigate(int i){
        if(i<0 || i>=catalog.Count)return;
        if(navigation!=null){
            pending=i;navigation.Cancel();Feedback(JumpState.Working,i,"正在定位第 "+(i+1)+" 条…");return;
        }
        if(busy){status.Text="正在读取目录，请稍候。";return;}
        busy=true;generation++;Buttons();
        try{
            do{
                pending=-1;var t=catalog[i];var h=host;string title=identity;
                navigation=new CancellationTokenSource();
                try{
                    Feedback(JumpState.Working,i,"正在定位第 "+(i+1)+" 条指令…");
                    var foreground=GetForegroundWindow();
                    if(foreground!=h && foreground!=Handle)throw new Exception("请先返回当前会话。");
                    if(foreground!=h)SetForegroundWindow(h);
                    var token=navigation.Token;
                    var pos=await Task.Run(()=>{Jump(h,title,t,catalog,token);return Locate(Same(h,title),catalog);});
                    token.ThrowIfCancellationRequested();current=i;landing=pos.Stamp;
                    Feedback(JumpState.Verified,i,"已核对 · 第 "+(i+1)+" 条指令首行");
                }catch(OperationCanceledException){}catch(Exception ex){if(pending<0)Feedback(JumpState.Failed,i,"第 "+(i+1)+" 条 · "+ex.Message);}
                finally{navigation.Dispose();navigation=null;}
                i=pending;
            }while(i>=0);
        }finally{busy=false;Buttons();}
    }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args){
        using(var mutex=new Mutex(false,@"Local\CodexNavigator.Interactive")){
            try{if(!mutex.WaitOne(0))return;}catch(AbandonedMutexException){}
            try{SetProcessDPIAware();Application.EnableVisualStyles();
                using(var form=new Navigator()){form.waitingForHost=true;Application.Run(form);}
            }finally{mutex.ReleaseMutex();}
        }
    }
}









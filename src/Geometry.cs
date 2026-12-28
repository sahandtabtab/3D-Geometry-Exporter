using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using V = System.Windows.Media.Media3D.Vector3D;

namespace GeometryExporter
{
    internal sealed class Camera
    {
        internal const double Deg = Math.PI/180;
        internal static readonly double Iso = Math.Acos(1/Math.Sqrt(3))/Deg;
        internal static readonly V X=new V(1,0,0), Y=new V(0,1,0), Z=new V(0,0,1);
        internal static double Dot(V a,V b) { return V.DotProduct(a,b); }
        internal static V Spherical(double r,double theta,double phi)
        {
            double t=theta*Deg,p=phi*Deg;
            return r*new V(Math.Sin(t)*Math.Cos(p),Math.Sin(t)*Math.Sin(p),Math.Cos(t));
        }
        internal static V Location(Item i) { return i.Spherical ? Spherical(i.A.X,i.A.Y,i.A.Z) : i.A; }
        internal readonly V Right,Up,View,Eye;
        internal readonly double Distance, K;
        internal readonly bool Perspective;

        internal Camera(Scene s)
        {
            View=Spherical(1,s.Theta,s.Phi);
            var cross=V.CrossProduct(Z,View);
            Right=cross.Length<1e-10 ? X : cross/cross.Length;
            Up=V.CrossProduct(View,Right);
            Perspective=s.Perspective;
            Distance=s.Distance*s.Main.Size;
            Eye=View*Distance;
            // Scale the pinhole image so the central sphere keeps the same
            // apparent radius as the orthographic view.
            K=Perspective ? Math.Sqrt(1-1/(s.Distance*s.Distance)) : 1;
        }
        private Vector Flat(V p) { return new Vector(Dot(p,Right),Dot(p,Up)); }
        internal Vector Project(V p)
        {
            if (!Perspective) return Flat(p);
            double w=1-Dot(p,View)/Distance;
            if (w<.01) throw new ArgumentException("Move the camera farther away. An object reaches the camera plane.");
            return Flat(p)*(K/w);
        }
        internal Vector Tangent(V p,V derivative)
        {
            if (!Perspective) return Flat(derivative);
            double w=1-Dot(p,View)/Distance;
            return (Flat(derivative)*K+Project(p)*(Dot(derivative,View)/Distance))/w;
        }
        internal double Bound(Item sphere)
        {
            V c=sphere.A;
            double r=sphere.Size;
            var p=Flat(c);
            double b=Math.Max(Math.Abs(p.X),Math.Abs(p.Y));
            if (!Perspective) return b+r;
            double z=Distance-Dot(c,View);
            if (z-r<.01*Distance) throw new ArgumentException("Increase the camera distance to fit "+sphere.Name+".");
            // Solve the two tangent lines to the sphere in a camera section.
            return K*Distance*(b*z+r*Math.Sqrt(b*b+z*z-r*r))/(z*z-r*r);
        }
    }

    internal sealed class Renderer
    {
        private const double Tau=2*Math.PI;
        private readonly Scene scene;
        private readonly Figure figure;
        private readonly Camera cam;
        private readonly Item[] balls;
        private readonly double scale;
        private static double Dot(V a,V b) { return V.DotProduct(a,b); }

        private Renderer(Scene s)
        {
            scene=s;
            figure=new Figure(s);
            cam=new Camera(s);
            balls=s.Items.Where(o=>o.Type==Kind.Sphere && o.Visible).ToArray();
            double r=s.Main.Size, extent=r;
            double padding=12;
            foreach (var i in s.Items.Where(o=>o.Visible))
            {
                padding=Math.Max(padding,i.Width+2);
                if (i.Type==Kind.Axes && i.Labels) padding=Math.Max(padding,32);
                switch (i.Type)
                {
                    case Kind.Sphere: extent=Math.Max(extent,cam.Bound(i)); break;
                    case Kind.Axes: extent=Math.Max(extent,r*i.Size); break;
                    case Kind.Circle: case Kind.Arc: extent=Math.Max(extent,cam.Bound(Host(i))); break;
                    case Kind.Point: extent=Math.Max(extent,Bound(Camera.Location(i))); break;
                    case Kind.Segment: case Kind.Vector: extent=Math.Max(extent,Math.Max(Bound(i.A),Bound(i.B))); break;
                    case Kind.Plane: extent=Math.Max(extent,Corners(i).Max(p=>Bound(p))); break;
                }
            }
            scale=Math.Min(Scene.Page/2/(extent+.09*r),(Scene.Page/2-padding)/extent);
        }

        private Item Host(Item i) { return scene.Items.First(x=>x.Id==i.Host); }
        private double Bound(V point)
        {
            var p=cam.Project(point);
            return Math.Max(Math.Abs(p.X),Math.Abs(p.Y));
        }
        private Point Page(Vector p) { return new Point(350+scale*p.X,350-scale*p.Y); }
        private string XY(Vector p)
        {
            var q=Page(p);
            return q.X.ToString("F4",CultureInfo.InvariantCulture)+","+q.Y.ToString("F4",CultureInfo.InvariantCulture);
        }
        private static void Basis(V normal,out V a,out V b)
        {
            var n=normal/normal.Length;
            a=V.CrossProduct(n,Math.Abs(n.Z)<.9 ? Camera.Z : Camera.X);
            a.Normalize();
            b=V.CrossProduct(n,a);
        }
        private static V[] Corners(Item plane)
        {
            V a,b; Basis(plane.A,out a,out b);
            a*=plane.Size; b*=plane.Size;
            var c=plane.B;
            return new[]{c-a-b,c+a-b,c+a+b,c-a+b};
        }

        internal static Figure Draw(Scene s)
        {
            s.Validate();
            var r=new Renderer(s);
            foreach (var i in s.Items.Where(o=>o.Visible))
            {
                switch (i.Type)
                {
                    case Kind.Sphere: r.Sphere(i); break;
                    case Kind.Axes: r.Axes(i); break;
                    case Kind.Circle: case Kind.Arc: r.Section(i); break;
                    case Kind.Segment: case Kind.Vector: r.Line(i,i.A,i.B,i.Name); break;
                    case Kind.Point:
                        var point=r.Page(r.cam.Project(Camera.Location(i)));
                        r.figure.Circle(i,Figure.Points,"point_"+i.Name,point,i.Width,true);
                        if (i.Labels) r.figure.Label(i,"label_"+i.Name,i.Name,point+new Vector(0,-i.Width-14));
                        break;
                    case Kind.Plane: r.Plane(i); break;
                }
            }
            return r.figure;
        }

        private bool Blocked(V p,Item ignore=null)
        {
            var ray=cam.Perspective ? cam.Eye-p : cam.View;
            ray.Normalize();
            foreach (var ball in balls)
            {
                if (ball==ignore) continue;
                var v=ball.A-p;
                double along=Dot(v,ray);
                double disc=ball.Size*ball.Size-V.CrossProduct(v,ray).LengthSquared;
                if (disc>1e-12*ball.Size*ball.Size && along+Math.Sqrt(disc)>1e-9*ball.Size) return true;
            }
            return false;
        }

        // Exact front/back cuts for a surface section, including the shifted
        // horizon of a perspective camera. Additional occluders can subdivide
        // each of these intervals further.
        private static List<double> Cuts(double start,double end,double c,double a,double b)
        {
            var result=new List<double> {start,end};
            double q=Math.Sqrt(a*a+b*b);
            if (q>1e-12 && Math.Abs(c)<q-1e-12)
            {
                double d=Math.Atan2(b,a), alpha=Math.Acos(-c/q);
                foreach (double t in new[]{ d-alpha,d+alpha })
                {
                    double p=start+((t-start)%Tau+Tau)%Tau;
                    if (p>start+1e-12 && p<end-1e-12) result.Add(p);
                }
            }
            result.Sort();
            return result;
        }

        // Subdivide only at changes in occlusion. Refine the transition
        // before drawing so a crossing never creates a polyline in the SVG.
        private static void Split(double start,double end,int samples,Func<double,bool> hidden,Action<double,double,bool> emit)
        {
            if (samples==0) { emit(start,end,hidden((start+end)/2)); return; }
            double last=start,from=start;
            bool state=hidden(start+(end-start)*1e-9);
            for (int k=1;k<=samples;k++)
            {
                double t=start+(end-start)*(k==samples ? 1-1e-9 : (double)k/samples);
                bool now=hidden(t);
                if (state!=now)
                {
                    double lo=last,hi=t;
                    for (int j=0;j<32;j++)
                    {
                        double mid=(lo+hi)/2;
                        if (hidden(mid)==state) lo=mid; else hi=mid;
                    }
                    double cut=(lo+hi)/2;
                    if (cut-from>1e-10) emit(from,cut,state);
                    state=now; from=cut;
                }
                last=t;
            }
            if (end-from>1e-10) emit(from,end,state);
        }

        private void Section(Item i)
        {
            var host=Host(i);
            var n=i.A/i.A.Length;
            double h=Dot(n,i.B);
            double radius=Math.Sqrt(Math.Max(0,host.Size*host.Size-h*h));
            V a,b; Basis(n,out a,out b);
            double start=0,end=Tau;
            if (i.Type==Kind.Arc)
            {
                start=i.Start*Camera.Deg;
                end=start+i.Sweep*Camera.Deg;
                if (end<start) { double tmp=start; start=end; end=tmp; }
            }
            string name=i.Name;
            if (i.Id>=2 && i.Id<=4 && name==new[]{"XY circle","XZ circle","YZ circle"}[i.Id-2])
                name="great_circle_"+name.Substring(0,2).ToLowerInvariant();
            Curve(i,name,host,host.A+h*n,radius*a,radius*b,start,end,false);
        }

        private void Sphere(Item i)
        {
            string name=i.Id==0 ? "sphere_silhouette" : i.Name+"_silhouette";
            V center=i.A, normal=cam.View;
            double r=i.Size;
            bool simple=(!cam.Perspective || i.Id==0) && balls.Length==1;
            if (simple) figure.Circle(i,Figure.Rim,name,Page(cam.Project(center)),scale*r,false);
            if (simple && !i.Fill) return;
            if (cam.Perspective)
            {
                var eye=cam.Eye-center;
                double f=r/eye.Length;
                normal=eye/eye.Length;
                center+=normal*(f*r);
                r*=Math.Sqrt(1-f*f);
            }
            V a,b; Basis(normal,out a,out b);
            if (i.Fill) figure.Path(i,Figure.Planes,name+"_fill",ArcPath(center,r*a,r*b,0,Tau)+" Z",false,.075);
            if (!simple) Curve(i,name,i,center,r*a,r*b,0,Tau,true);
        }

        private void Curve(Item item,string name,Item host,V center,V a,V b,double start,double end,bool rim)
        {
            var axis=cam.Perspective ? (cam.Eye-host.A)/cam.Distance : cam.View;
            double c=Dot(center-host.A,axis)-(cam.Perspective ? host.Size*host.Size/cam.Distance : 0);
            double u=Dot(a,axis), v=Dot(b,axis);
            var cuts=rim ? new List<double>{start,end} : Cuts(start,end,c,u,v);
            int front=0, back=0;
            bool others=balls.Any(o=>o!=host);
            for (int k=1;k<cuts.Count;k++)
            {
                double lo=cuts[k-1],hi=cuts[k],mid=(lo+hi)/2;
                bool rear=!rim && c+u*Math.Cos(mid)+v*Math.Sin(mid)<-1e-12*host.Size;
                Split(lo,hi,others && !rear ? Math.Max(12,(int)Math.Ceiling((hi-lo)*96)) : 0,
                    t=>rear || (others && Blocked(center+a*Math.Cos(t)+b*Math.Sin(t),host)),
                    (s,e,hidden)=>{
                        string id=name+(hidden ? "_back_"+(++back) : "_front_"+(++front));
                        figure.Path(item,hidden ? Figure.Hidden : rim ? Figure.Rim : Figure.Front,
                            id,ArcPath(center,a,b,s,e),hidden);
                    });
            }
        }
        private string ArcPath(V c,V a,V b,double start,double end)
        {
            int count=Math.Max(1,(int)Math.Ceiling((end-start)/(Math.PI/2)));
            var path=new StringBuilder("M "+XY(cam.Project(c+a*Math.Cos(start)+b*Math.Sin(start))));
            for (int k=0;k<count;k++)
                Bezier(path,c,a,b,start+(end-start)*k/count,start+(end-start)*(k+1)/count,0);
            return path.ToString();
        }
        private void Bezier(StringBuilder path,V c,V a,V b,double t,double u,int depth)
        {
            V p=c+a*Math.Cos(t)+b*Math.Sin(t), q=c+a*Math.Cos(u)+b*Math.Sin(u);
            double factor=(4.0/3)*Math.Tan((u-t)/4);
            Vector x=cam.Project(p), y=cam.Project(q);
            var f=x+factor*cam.Tangent(p,b*Math.Cos(t)-a*Math.Sin(t));
            var g=y-factor*cam.Tangent(q,b*Math.Cos(u)-a*Math.Sin(u));
            if (cam.Perspective && depth<10)
            {
                double m=(t+u)/2;
                var exact=cam.Project(c+a*Math.Cos(m)+b*Math.Sin(m));
                if ((u-t)>Math.PI/4 || ((x+3*f+3*g+y)/8-exact).Length*scale>.025)
                {
                    Bezier(path,c,a,b,t,m,depth+1); Bezier(path,c,a,b,m,u,depth+1); return;
                }
            }
            path.Append(" C ").Append(XY(f)).Append(" ").Append(XY(g)).Append(" ").Append(XY(y));
        }

        private void Axes(Item i)
        {
            double r=scene.Main.Size;
            var enabled=new[]{i.X,i.Y,i.Z};
            var axes=new[]{Camera.X,Camera.Y,Camera.Z};
            for (int k=0;k<3;k++)
            {
                if (!enabled[k]) continue;
                var axis=axes[k];
                string name="xyz"[k]+"_axis";
                double depth=Dot(axis,cam.View);
                var dir=new Vector(Dot(axis,cam.Right),Dot(axis,cam.Up));
                if (dir.Length>=1e-10)
                {
                    dir.Normalize();
                    var far=dir*(r*i.Size);
                    if (Math.Abs(depth)<1e-10 || !scene.Main.Visible)
                        AxisPath(i,name,-far,far,false);
                    else
                    {
                        double sign=depth>0 ? 1 : -1;
                        var edge=-sign*r*dir;
                        var surface=cam.Project(-sign*r*axis);
                        AxisPath(i,name+"_outer_back",-sign*far,edge,false);
                        AxisPath(i,name+"_occluded",edge,surface,true);
                        AxisPath(i,name+"_visible",surface,sign*far,false);
                    }
                    if (i.Arrows) Arrow(i,name,far,dir,12/scale,false,Figure.Axes);
                    if (i.Labels) figure.Label(i,name+"_label","xyz"[k].ToString(),Page(far+dir*(15/scale)));
                }
                if (i.Marks) foreach (double sign in new[]{1.0,-1.0})
                    figure.Circle(i,Figure.Points,name+(sign>0 ? "_plus" : "_minus")+"_surface_point",
                        Page(cam.Project(sign*r*axis)),3.2,true);
            }
            if (i.Center) figure.Circle(i,Figure.Points,"origin",Page(new Vector()),3.2,true);
        }
        private void AxisPath(Item i,string id,Vector p,Vector q,bool hidden)
        {
            figure.Path(i,Figure.Axes,id,"M "+XY(p)+" L "+XY(q),hidden);
        }

        private void Plane(Item i)
        {
            var corners=Corners(i);
            if (i.Fill) figure.Path(i,Figure.Planes,i.Name+"_fill","M "+String.Join(" L ",corners.Select(p=>XY(cam.Project(p))))+" Z",false,.12);
            for (int k=0;k<4;k++) Line(i,corners[k],corners[(k+1)%4],i.Name+"_edge_"+k);
        }

        private static void Roots(List<double> list,double a,double b,double c)
        {
            if (Math.Abs(a)<1e-14)
            {
                if (Math.Abs(b)>1e-14) list.Add(-c/b);
                return;
            }
            double d=b*b-4*a*c;
            if (d<0) return;
            list.Add((-b-Math.Sqrt(d))/(2*a));
            list.Add((-b+Math.Sqrt(d))/(2*a));
        }
        private void Line(Item i,V start,V end,string name)
        {
            var d=end-start;
            var cuts=new List<double>{0,1};
            // Visibility may change at either the sphere surface or its
            // tangent cylinder (orthographic) / tangent cone (perspective).
            if (!i.Overlay) foreach (var ball in balls)
            {
                double r2=ball.Size*ball.Size;
                var p=start-ball.A;
                Roots(cuts,d.LengthSquared,2*Dot(p,d),p.LengthSquared-r2);
                var eye=cam.Perspective ? cam.Eye-ball.A : cam.View;
                var a=V.CrossProduct(p,eye);
                var b=V.CrossProduct(d,eye);
                var ray=cam.Perspective ? start-cam.Eye : cam.View;
                var delta=cam.Perspective ? d : new V();
                Roots(cuts,b.LengthSquared-r2*delta.LengthSquared,2*(Dot(a,b)-r2*Dot(ray,delta)),a.LengthSquared-r2*ray.LengthSquared);
            }
            var ts=cuts.Where(t=>t>=0 && t<=1).OrderBy(t=>t).ToList();
            bool hidden=false;
            int index=0;
            for (int k=1;k<ts.Count;k++)
            {
                double a=ts[k-1],b=ts[k];
                if (b-a<1e-10) continue;
                hidden=!i.Overlay && Blocked(start+d*((a+b)/2));
                var path="M "+XY(cam.Project(start+a*d))+" L "+XY(cam.Project(start+b*d));
                figure.Path(i,hidden ? Figure.Hidden : Figure.Lines,name+"_"+(++index),path,hidden);
            }
            if (i.Type!=Kind.Vector || (hidden && scene.Hidden==2)) return;
            var tip=cam.Project(end); var v=tip-cam.Project(start);
            if (v.Length*scale<.1) return;
            double length=Math.Min(v.Length*.45,Math.Min(24,8+i.Width*2.5)/scale);
            v.Normalize();
            Arrow(i,name,tip,v,length,hidden,hidden ? Figure.Hidden : Figure.Lines);
        }
        private void Arrow(Item i,string name,Vector tip,Vector v,double length,bool hidden,int layer)
        {
            var perp=new Vector(-v.Y,v.X)*length*.4;
            var tail=tip-v*length;
            figure.Path(i,layer,name+"_head",
                "M "+XY(tip)+" L "+XY(tail+perp)+" L "+XY(tail-perp)+" Z",hidden,1);
        }
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ArcticFoxDesktopPet
{
    // Each joint owns local-space geometry, so paws, face and markings travel together.
    internal sealed class FoxModel
    {
        private sealed class Joint
        {
            internal readonly Model3DGroup Parts = new Model3DGroup();
            internal readonly AxisAngleRotation3D Pitch = Rotation(1, 0, 0);
            internal readonly AxisAngleRotation3D Yaw = Rotation(0, 1, 0);
            internal readonly AxisAngleRotation3D Roll = Rotation(0, 0, 1);
            internal readonly TranslateTransform3D Position;
            internal Joint(Model3DGroup parent, double x, double y, double z)
            {
                Position = new TranslateTransform3D(x, y, z);
                Transform3DGroup transform = new Transform3DGroup();
                foreach (AxisAngleRotation3D axis in new[] { Pitch, Yaw, Roll })
                    transform.Children.Add(new RotateTransform3D(axis));
                transform.Children.Add(Position);
                Parts.Transform = transform;
                parent.Children.Add(Parts);
            }
            private static AxisAngleRotation3D Rotation(double x, double y, double z)
            { return new AxisAngleRotation3D(new Vector3D(x,y,z), 0); }
        }

        internal readonly Viewport3D View = new Viewport3D();
        private readonly Joint root, body, head, tail;
        private readonly Joint[] legs = new Joint[4], paws = new Joint[4], ears = new Joint[2], eyes = new Joint[2];
        private DateTime lastPose;
        private readonly MeshGeometry3D tailFur = new MeshGeometry3D();
        private readonly MeshGeometry3D tailTip = new MeshGeometry3D();
        private double curl;
        private readonly Point3D[] ring = new Point3D[4];
        private readonly Point3D[] nextRing = new Point3D[4];
        private double eyelid = 1;
        private readonly ScaleTransform3D[] lids = new ScaleTransform3D[2];

        internal FoxModel()
        {
            Model3DGroup scene = new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(177,184,193)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(103,100,93), new Vector3D(.5,-1,-.8)));
            root = new Joint(scene, 0,0,0);
            body = new Joint(root.Parts, 0,2.15,0);
            Box(body,0,.95,-.6, 3.3,2.8,5.1,"#E1E5E2");
            head = new Joint(body.Parts,0,1.95,1.6);
            Box(head,0,.45,.35, 4.55,3.48,3.22,"#F2F1EB");
            Box(head,0,-.43,2.12, 1.78,1.06,1.36,"#E5E6DF");
            Box(head,0,-.25,2.72, 1.65,.72,.30,"#242721");
            for(int i=0;i<2;i++)
            {
                int side = i==0 ? -1 : 1;
                ears[i]=new Joint(head.Parts,side*1.43,2.12,.22);
                Box(ears[i],0,.64,0,1.05,1.48,.84,"#E9EAE4");
                Box(ears[i],0,.58,.425,.52,.78,.04,"#B1BCB9");
                eyes[i]=new Joint(head.Parts,side*1.25,.43,1.984);
                lids[i]=new ScaleTransform3D(1,1,1);
                Joint lid=new Joint(eyes[i].Parts,0,0,0);
                lid.Parts.Transform=lids[i];
                Box(lid,0,0,0,.68,.69,.12,"#282B25");
                // Stepped silver cheek and flank pixels echo the sheet's subtle fur shading.
                Box(head,side*2.278,-.60,.17,.032,.48,1.22,"#DDE1DE");
                Box(head,side*2.278,-.37,-.55,.032,.45,.47,"#DDE1DE");
                Box(body,side*1.657,.65,-1.62,.034,.59,1.03,"#D3DAD7");
            }
            for(int i=0;i<4;i++)
            {
                legs[i]=new Joint(body.Parts,(i%2==0?-1:1)*1.06,.12,i<2?1.05:-2.16);
                Box(legs[i],0,-.84,0,.92,2.08,1.03,"#DBE0DE");
                paws[i]=new Joint(legs[i].Parts,0,-1.70,0);
                Box(paws[i],0,-.17,.045,.94,.76,1.16,"#52686D");
            }
            tail=new Joint(body.Parts,0,1.12,-2.56);
            AddTailSurface(tailFur, 4, "#D1DBDA");
            AddTailSurface(tailTip, 2, "#F2F2EB");
            View.Camera=new OrthographicCamera(new Point3D(0,9.05,23),new Vector3D(0,-4.9,-23),new Vector3D(0,1,0),10.8);
            View.Children.Add(new ModelVisual3D { Content=scene });
            View.IsHitTestVisible=false;
        }

        // Adjacent lengths share the same rectangular cross-section at each bend.
        // This keeps the white tip joined even as the tail wraps around the flank.
        private void AddTailSurface(MeshGeometry3D mesh, int lengths, string color)
        {
            int quads = lengths * 4 + 1;
            for (int q=0; q<quads; q++)
            {
                int first=q*4;
                for (int i=0;i<4;i++) mesh.Positions.Add(new Point3D());
                foreach(int i in new[]{0,1,2,0,2,3}) mesh.TriangleIndices.Add(first+i);
            }
            var material = new DiffuseMaterial(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));
            material.Freeze();
            tail.Parts.Children.Add(new GeometryModel3D(mesh, material));
        }

        private static void TailRing(Point3D[] points, Point3D center, double yaw, double width, double height)
        {
            for(int i=0;i<4;i++)
            {
                double side=(i==0||i==3 ? -1:1)*width*.5;
                points[i]=new Point3D(center.X+Math.Cos(yaw)*side,
                    center.Y+(i<2 ? -.5:.5)*height,center.Z-Math.Sin(yaw)*side);
            }
        }

        private static readonly double[] FurWidth = {1.12,1.50,1.78,1.83,1.61,1.28};
        private static readonly double[] FurHeight = {1.03,1.30,1.48,1.52,1.38,1.11};
        private static readonly double[] Bend = {0,30,61,84,101,112};
        private void ShapeTail(double bend)
        {
            Point3D center=new Point3D();
            TailRing(nextRing,center,0,FurWidth[0],FurHeight[0]);

            // Keep the first ring inside the rump in body space while the
            // remaining rings follow the tail joint around the flank.
            TailRing(ring,new Point3D(0,1.06,-2.19),0,1.06,1.05);
            GeneralTransform3D fromBody = tail.Parts.Transform.Inverse;
            for (int j=0;j<4;j++)
            {
                ring[j]=fromBody.Transform(ring[j]);
                tailFur.Positions[64+j]=ring[j];
            }
            WriteTailSegment(tailFur,0);
            Array.Copy(nextRing,ring,4);
            for(int i=0;i<5;i++)
            {
                double yaw=(Bend[i]+Bend[i+1])*.5*bend*Math.PI/180;
                double length=.72+.22*Math.Abs(bend);
                center.X-=Math.Sin(yaw)*length;
                center.Z-=Math.Cos(yaw)*length;
                TailRing(nextRing,center,Bend[i+1]*bend*Math.PI/180,FurWidth[i+1],FurHeight[i+1]);
                MeshGeometry3D mesh=i<3?tailFur:tailTip;
                WriteTailSegment(mesh,i<3?i+1:i-3);
                Array.Copy(nextRing,ring,4);
            }
            for(int j=0;j<4;j++) tailTip.Positions[32+j]=ring[3-j];
        }
        private void WriteTailSegment(MeshGeometry3D mesh, int segment)
        {
            int offset=segment*16;
            for (int j=0;j<4;j++)
            {
                int k=(j+1)%4;
                mesh.Positions[offset++]=ring[j];
                mesh.Positions[offset++]=nextRing[j];
                mesh.Positions[offset++]=nextRing[k];
                mesh.Positions[offset++]=ring[k];
            }
        }

        private static void Box(Joint joint,double x,double y,double z,double w,double h,double d,string color)
        {
            MeshGeometry3D mesh=new MeshGeometry3D();
            for(int i=0;i<8;i++)
                mesh.Positions.Add(new Point3D(x+((i&1)==0?-.5:.5)*w,y+((i&2)==0?-.5:.5)*h,z+((i&4)==0?-.5:.5)*d));
            int[] faces={4,5,7,6, 1,0,2,3, 0,4,6,2, 5,1,3,7, 2,6,7,3, 0,1,5,4};
            // Split vertices at edges to keep planar Minecraft-style lighting.
            MeshGeometry3D flat=new MeshGeometry3D();
            for(int i=0;i<24;i+=4)
            {
                for(int j=0;j<4;j++) flat.Positions.Add(mesh.Positions[faces[i+j]]);
                foreach(int j in new[]{0,1,2,0,2,3}) flat.TriangleIndices.Add(i+j);
            }
            var material=new DiffuseMaterial(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));
            var part=new GeometryModel3D(flat,material);
            part.Freeze();
            joint.Parts.Children.Add(part);
        }

        internal void Pose(PetMode mode,DateTime now,double age,double turn,double stride,double speed,Vector gaze,double nod,double verticalSpeed,bool workSquint)
        {
            double elapsed=lastPose==default(DateTime)?1:Math.Max(0,(now-lastPose).TotalSeconds);
            double blend=1-Math.Exp(-12*elapsed);
            bool noticingTyping=mode==PetMode.Focus && age<.22;
            double headBlend=noticingTyping?1-Math.Exp(-48*elapsed):blend;
            lastPose=now;
            bool sleep=mode==PetMode.Sleep;
            bool sit=mode==PetMode.Sit||mode==PetMode.Focus||mode==PetMode.Petted||mode==PetMode.BerryTreat;
            bool bow=mode==PetMode.Stretch||(mode==PetMode.Play&&age<.58);
            bool tucked=mode==PetMode.Dragged||mode==PetMode.Drop;
            bool happyHop=mode==PetMode.BerryHop;
            bool leap=mode==PetMode.Pounce||mode==PetMode.Jump||happyHop;
            bool gait=mode==PetMode.Walk||mode==PetMode.Run||mode==PetMode.Chase;
            double phase=stride*2*Math.PI;
            bool feeding=mode==PetMode.BerryTreat;
            bool landing=mode==PetMode.Land;
            double bound=gait ? Math.Max(0, Math.Min(1,(speed-53)/55)) : 0;
            double bodyBlend=gait || noticingTyping ? 1-Math.Exp(-32*elapsed) : blend;
            double breath=Math.Sin(age*(sleep?1.9:3.3));
            double nestle=sleep? Math.Exp(-age*4)*Math.Sin(age*11):0;
            double sleepSide = turn < 0 ? -1 : 1;
            double rock=Math.Sin(phase+.40)*bound;
            double impact=landing ? Math.Exp(-age*9)*Math.Sin(Math.Min(age/.12,1)*Math.PI*.5) : 0;
            double ascent=Math.Max(-1,Math.Min(1,-verticalSpeed/325));
            double chew=feeding ? Math.Sin((age-.63)*32)*Math.Min(1,Math.Max(0,(age-.63)*20))*Math.Max(0,1-(age-.63)*1.35) : 0;
            root.Yaw.Angle=turn*43;

            double bodyPitch=sleep?0:sit?-24:bow?16:mode==PetMode.Crouch?9:leap?-9*ascent:7*rock+10*impact;
            double height=sleep?.59:sit?1.68:bow?1.90:2.13;
            height+=bound*(.08-.28*Math.Cos(phase+.35))-.28*impact;
            body.Position.OffsetY+=(height+(sleep?.032:.023)*breath-body.Position.OffsetY)*bodyBlend;
            Ease(body.Pitch,bodyPitch,bodyBlend);
            Ease(head.Yaw,sleep?(-70*turn+nestle*9*sleepSide):gaze.X*3.2,headBlend);
            double headPitch=sleep?(-3+nestle*5):bow?-13:sit?20+gaze.Y*2+nod*7:gaze.Y*2;
            if (gait) headPitch=-bodyPitch-8*bound+2*rock;
            if (happyHop) headPitch=-11*Math.Sin(Math.Min(1,age/.44)*Math.PI);
            if (feeding) headPitch+=6*Math.Sin(Math.Min(1,age/.82)*Math.PI)+4*chew;
            if (noticingTyping) headPitch-=8*Math.Max(0,1-age/.22);
            Ease(head.Pitch,headPitch,gait?bodyBlend:headBlend);
            double curiosity=mode==PetMode.Curious ? Math.Sin(Math.Min(1,age/.8)*Math.PI*.5)*9 : 0;
            Ease(head.Roll,sleep?9*sleepSide:(curiosity+(mode==PetMode.Petted?-7:sit?2:0))*turn,blend);
            head.Position.OffsetY+=((sleep?1.04:1.95)-head.Position.OffsetY)*blend;
            head.Position.OffsetX+=((sleep?-.39*turn:0)-head.Position.OffsetX)*blend;
            double tailSway=gait?Math.Sin(phase-.65)*(5+7*bound):Math.Sin(age*(leap?7:2.4))*(tucked?12:5);
            Ease(tail.Yaw,sleep?98*turn:sit?80*turn:tailSway,blend);
            Ease(tail.Pitch,sleep?-2:sit?-4:bow?20:9-7*bound*Math.Sin(phase-.45), blend);
            double side=turn<0?-1:1;
            tail.Position.OffsetX+=((sleep?-side*1.15:sit?-side*.80:0)-tail.Position.OffsetX)*blend;
            tail.Position.OffsetY+=((sleep?.54:sit?.52:1.12)-tail.Position.OffsetY)*blend;
            double targetCurl=sleep?side:sit?.79*side:.035*Math.Sin(age*2.4);
            curl+=(targetCurl-curl)*blend;
            ShapeTail(curl);
            for(int i=0;i<4;i++)
            {
                bool front=i<2;
                // Diagonal pairs alternate at a walk. At speed the hind pair
                // takes off together, with a slight lead between left and right.
                double walkPhase=phase+(i==0||i==3?0:Math.PI);
                double runPhase=phase+(front?0:Math.PI)+(i%2)*.48;
                double swing=Math.Sin(walkPhase)*(1-bound)+Math.Sin(runPhase)*bound;
                double recovery=Math.Max(0,Math.Cos(walkPhase)*(1-bound)+Math.Cos(runPhase)*bound);
                double pitch=0, pawPitch=0;
                if (sit)
                {
                    pitch=front?22:-51;
                    pawPitch=front?2:75;
                }
                else if (sleep)
                {
                    pitch=front?91:-92;
                    pawPitch=front?-9:9;
                }
                else if (bow) pitch=front?-42:4;
                else if (tucked)
                {
                    pitch=(front?12:24)+5*Math.Sin(age*5+i*.8)*Math.Exp(-age);
                    pawPitch=-10;
                }
                else if (leap)
                {
                    pitch=front?-27+18*ascent:30+19*ascent;
                    pawPitch=front?12:-8;
                }
                else if (landing)
                {
                    pitch=(front?-12:13)*impact;
                    pawPitch=-pitch;
                }
                else if (gait)
                {
                    pitch=swing*Math.Min(43,speed*.43);
                    pawPitch=-pitch*.48+recovery*(8+9*bound)*Math.Min(1,speed/55);
                }
                Ease(legs[i].Pitch,pitch,bodyBlend);
                Ease(paws[i].Pitch,pawPitch,bodyBlend);
            }
            double open=sleep?.11:happyHop?.28:mode==PetMode.Petted?.21:tucked?.57:mode==PetMode.Focus&&workSquint?.36:age%4.85>4.70?.12:1;
            eyelid+=(open-eyelid)*blend;
            for(int i=0;i<2;i++)
            {
                lids[i].ScaleY=eyelid;
                eyes[i].Position.OffsetX=(i==0?-1:1)*1.25+gaze.X*.035;
                eyes[i].Position.OffsetY=.43-gaze.Y*.035;
                Ease(ears[i].Roll,(i==0?1:-1)*(tucked?39:sleep?22:3),blend);
                double flick=sit && i==0 ? Math.Pow(Math.Max(0,Math.Cos(age*1.6-2)),20)*9 : 0;
                Ease(ears[i].Pitch,(tucked?-29:mode==PetMode.Focus?nod*11-8:gait?rock*7-8*bound:0)-flick,headBlend);
            }
        }
        internal Point MuzzleOnScreen(double size)
        {
            Point3D muzzle = head.Parts.Transform.Transform(new Point3D(0,-.34,2.85));
            muzzle = root.Parts.Transform.Transform(body.Parts.Transform.Transform(muzzle));
            var camera = (OrthographicCamera)View.Camera;
            Vector3D forward = camera.LookDirection;
            forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection);
            right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward);
            Vector3D offset = muzzle - camera.Position;
            return new Point(size*(.5+Vector3D.DotProduct(offset,right)/camera.Width),
                size*(.5-Vector3D.DotProduct(offset,up)/camera.Width));
        }

        private static void Ease(AxisAngleRotation3D rotation,double target,double blend)
        { rotation.Angle+=(target-rotation.Angle)*blend; }
    }
}

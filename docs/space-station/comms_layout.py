"""Single geometry/layout source for the SL-1 communications pallet.

Coordinates below use the L3 service face: X across, Y up, Z into the bay.
Both station blockout and Unity export consume these exact metre dimensions.
"""
import math
from mathutils import Vector

REVISION = 6
ANCHOR = (218, -10, 10)
YAW_DEG = 65
WHITE, GRAY, STEEL, ORANGE, DARK, GRIP, LAMP, HINT, SOLAR, CYAN = range(10)

def local_to_station(p):
    x,y,z=p; a=math.radians(YAW_DEG)
    return (ANCHOR[0]+x*math.cos(a)-z*math.sin(a),
            ANCHOR[1]+x*math.sin(a)+z*math.cos(a), ANCHOR[2]+y)

def station_to_local(p):
    x,y,z=(p[i]-ANCHOR[i] for i in range(3)); a=math.radians(YAW_DEG)
    return (x*math.cos(a)+y*math.sin(a),z,-x*math.sin(a)+y*math.cos(a))

class Geometry:
    def __init__(self): self.v=[]; self.f=[]; self.m=[]
    def solid(self,v,f,mat):
        n=len(self.v); self.v.extend(v); self.f.extend(tuple(n+i for i in face) for face in f); self.m.extend([mat]*len(f))
    def box(self,c,s,mat):
        v=[tuple(c[i]+q[i]*s[i]/2 for i in range(3)) for q in
           [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
        self.solid(v,[(0,3,2,1),(4,5,6,7),(0,1,5,4),(3,7,6,2),(0,4,7,3),(1,2,6,5)],mat)
    def beam(self,a,b,w,mat):
        a,b=Vector(a),Vector(b); d=(b-a).normalized()
        ref=Vector((0,1,0)) if abs(d.y)<.9 else Vector((0,0,1))
        r=d.cross(ref).normalized()*w/2; u=r.normalized().cross(d).normalized()*w/2
        self.solid([tuple(p+x*r+y*u) for p in (a,b) for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]],
                   [(0,3,2,1),(4,5,6,7),(0,1,5,4),(3,7,6,2),(0,4,7,3),(1,2,6,5)],mat)
    def ring(self,c,outer,inner,depth,mat,n=48,start=0,end=360):
        v=[]
        for k in range(n+1):
            t=math.radians(start+(end-start)*k/n)
            v.extend([(c[0]+r*math.cos(t),c[1]+r*math.sin(t),c[2]+z)
                      for r,z in [(inner,-depth/2),(outer,-depth/2),(inner,depth/2),(outer,depth/2)]])
        f=[(0,2,3,1),(4*n,4*n+1,4*n+3,4*n+2)]
        for k in range(n):
            a=4*k; b=a+4
            f.extend([(a,b,b+1,a+1),(a+2,a+3,b+3,b+2),(a,a+2,b+2,b),(a+1,b+1,b+3,a+3)])
        self.solid(v,f,mat)
    def cyl(self,c,r,d,mat,n=16):
        v=[(c[0]+r*math.cos(k*math.tau/n),c[1]+r*math.sin(k*math.tau/n),c[2]+z)
           for z in [-d/2,d/2] for k in range(n)]
        f=[tuple(range(n-1,-1,-1)),tuple(range(n,2*n))]
        f.extend((k,(k+1)%n,(k+1)%n+n,k+n) for k in range(n))
        self.solid(v,f,mat)
    def bolt(self,x,y,z,r=.014):
        self.cyl((x,y,z),r*1.4,.008,DARK,12); self.cyl((x,y,z-.008),r,.014,STEEL,6)
    def frame(self,c,w,h,b,d,mat):
        for s in [-1,1]:
            self.box((c[0]+s*(w-b)/2,c[1],c[2]),(b,h,d),mat)
            self.box((c[0],c[1]+s*(h-b)/2,c[2]),(w-2*b,b,d),mat)


RESERVE_HOME = (15, 0, 32)
RESERVE_TRAVEL = 20
RESERVE_OUTREACH = 4
REFLECTOR_RADIUS = 17
PETALS = 12
FOLDED_ANGLE = 100


def service_parts():
    """Cabinet bolts directly onto the fixed spine; no walking platform."""
    parts={}; b=Geometry()
    b.box((0,0,1.05),(3.44,3.5,1.28),WHITE)
    b.frame((0,0,.36),3.49,3.55,.14,.18,STEEL)
    for x in [-1.6,1.6]:
        b.box((x,0,.21),(.16,3.25,.20),GRAY)
        for y in [-1.48,0,1.48]: b.bolt(x,y,.09,.035)
    b.box((0,1.52,.19),(3.06,.25,.14),DARK)
    for y in [-1.12,1.12]: b.box((0,y,.32),(3.02,.075,.18),STEEL)
    for x in [-1.38,1.38]: b.box((x,0,.25),(.085,2.4,.2),ORANGE)
    parts['IntegratedServiceCabinet']=b
    b=Geometry()
    # Short mounting shoes end on the existing top/side chords, not a platform.
    for x in [-1.8,1.8]:
        for y in [-1.4,1.4]:
            foot=station_to_local((local_to_station((x,y,1.7))[0],-8,8))
            b.beam((x,y,1.65),foot,.18,STEEL)
            b.box((x,y,1.68),(.3,.25,.16),STEEL)
    for y in [-1.5,1.5]: b.beam((-1.95,y,1.7),(1.95,y,1.7),.18,STEEL)
    parts['StationPanelMount']=b
    b=Geometry()
    # Protected harness follows the top chord to the reserve equipment bay.
    via=station_to_local((215,-8,8))
    dest=(15,-7,30)
    for offset in [-.18,0,.18]:
        b.beam((-.8+offset,-1.4,1.8),via,.1,DARK)
        b.beam(via,dest,.1,DARK)
    b.box((-.8,-1.2,1.8),(.65,.7,.45),STEEL)
    parts['ProtectedPowerAndDataTrunk']=b
    b=Geometry(); cx=15
    # Full-size twelve-petal reflector stows longitudinally in this bay.
    for x in [cx-8,cx+8]: b.box((x,0,30),(.35,16,24),WHITE)
    b.box((cx,-8,30),(16,.4,24),STEEL)
    b.box((cx,0,42),(16,16,.35),GRAY)
    b.box((cx,0,18),(16,16,.35),WHITE)
    b.frame((cx,0,17.76),16,16,.35,.18,STEEL)
    for y in [-6,-5.4,-4.8]: b.box((cx,y,17.67),(11,.18,.12),DARK)
    b.box((cx,2,17.68),(10,1.8,.12),DARK)
    # Internal guide columns leave the folded antenna envelope unobstructed.
    for dx in [-7.3,7.3]:
        b.beam((cx+dx,-7.8,24),(cx+dx,7.8,24),.3,STEEL)
    b.v=[(x,y,z+10) for x,y,z in b.v]
    parts['ReserveStowageBay']=b
    return parts


def reflector_petal(index):
    """A closed 30-degree paraboloid sector; vertices relative to inner hinge."""
    b=Geometry(); angle=index*math.tau/PETALS
    hinge=(1.2*math.cos(angle),1.2*math.sin(angle),0)
    vertices=[]; faces=[]; na,nr=8,10
    for ir in range(nr+1):
        r=1.2+15.8*ir/nr
        for ia in range(na+1):
            a=angle+math.radians(-15+30*ia/na)
            vertices.append((r*math.cos(a)-hinge[0],r*math.sin(a)-hinge[1],-.020*r*r))
    for ir in range(nr):
        for ia in range(na):
            i=ir*(na+1)+ia; faces.append((i,i+1,i+na+2,i+na+1))
    nv=len(vertices)
    shell=faces+[tuple(nv+i for i in reversed(f)) for f in faces]
    border=list(range(na+1))+[ir*(na+1)+na for ir in range(1,nr+1)]+list(range(nr*(na+1)+na-1,nr*(na+1)-1,-1))+[ir*(na+1) for ir in range(nr-1,0,-1)]
    for i,a in enumerate(border):
        c=border[(i+1)%len(border)]; shell.append((a,c,c+nv,a+nv))
    b.solid(vertices+[(x,y,z+.12) for x,y,z in vertices],shell,WHITE)
    for da in [-15,0,15]:
        a=angle+math.radians(da)
        b.beam((1.2*math.cos(a)-hinge[0],1.2*math.sin(a)-hinge[1],0),
               (17*math.cos(a)-hinge[0],17*math.sin(a)-hinge[1],-5.8),.16,STEEL)
    return b,hinge,(-math.sin(angle),math.cos(angle),0)


def reserve_parts():
    """Moving mesh definitions shared by the station's parked pose and L3."""
    parts={}
    for sign,name in [(-1,'HatchL'),(1,'HatchR')]:
        b=Geometry(); b.box((-sign*3.9,0,0),(7.8,.3,23.5),GRAY)
        b.box((-sign*3.9,.2,0),(7.2,.12,22.5),WHITE)
        b.beam((-sign*.4,.3,-10.5),(-sign*.4,.3,10.5),.14,ORANGE)
        parts[name]=b
    b=Geometry()
    b.beam((0,0,0),(0,1,0),.9,GRAY)
    parts['Mast']=b
    b=Geometry(); b.beam((0,0,0),(0,0,-1),.8,STEEL)
    parts['Boom']=b
    b=Geometry(); b.cyl((0,0,0),1.3,2,STEEL,32)
    b.ring((0,0,-1.1),1.5,1.1,.3,ORANGE,32)
    b.beam((0,-2,1),(0,0,1),.8,STEEL)
    parts['AntennaAssembly']=b
    b=Geometry(); b.beam((0,0,0),(0,0,-10),.3,STEEL)
    b.cyl((0,0,-10),.7,.65,GRAY,24)
    parts['Feed']=b
    for i in range(PETALS): parts['Petal'+str(i)]=reflector_petal(i)[0]
    return parts


def reserve_origins():
    origins={'AntennaAssembly':RESERVE_HOME,'Feed':(0,0,0),
        'Mast':(15,-7,33),'Boom':(15,0,33),'HatchL':(7,8.2,40),'HatchR':(23,8.2,40)}
    for i in range(PETALS): origins['Petal'+str(i)]=reflector_petal(i)[1]
    return origins


def backbone_parts():
    """Direct saddles on the main spine replace the remote elevated pallet."""
    parts={}; b=Geometry()
    # Saddle girders follow the real station spine, all at its upper chords.
    for sy in [-8,8]:
        for sz in [8,10]: b.beam(station_to_local((178,sy,sz)),station_to_local((248,sy,sz)),.55,STEEL)
    for sx in [178,195,212,230,248]:
        b.beam(station_to_local((sx,-8,10)),station_to_local((sx,8,10)),.5,STEEL)
        for sy in [-8,8]: b.beam(station_to_local((sx,sy,8)),station_to_local((sx,sy,10)),.4,STEEL)
    # Short lateral outriggers; no 50 m stand-off tower and no walking deck.
    for cx in [-23]:
        for dz in [18,26]:
            target=(cx,-2,dz)
            sx,sy,sz=local_to_station(target)
            foot=station_to_local((sx,max(-8,min(8,sy)),8))
            b.beam(foot,target,.55,STEEL)
        b.beam((cx,-2,18),(cx,-2,26),.55,STEEL)
    # Reserve bay lower saddle and the telescopic mast load path.
    for x in [7,23]:
        for z in [30,50]:
            sx,sy,sz=local_to_station((x,-8,z))
            b.beam(station_to_local((sx,max(-8,min(8,sy)),8)),(x,-8,z),.6,STEEL)
        b.beam((x,-8,30),(x,-8,50),.55,STEEL)
    b.beam((7,-8,33),(23,-8,33),.6,STEEL)
    parts['SpineSaddles']=b
    # A short access lock is attached directly to the fixed service tunnel.
    b=Geometry(); start=station_to_local((235,0,0)); end=station_to_local((235,-11,0))
    b.beam(start,end,3.2,WHITE)
    b.box(end,(3.8,3.8,.6),GRAY)
    parts['RobotSpineAirlock']=b
    cx=-23; damaged=True
    b=Geometry(); cy,cz=26,22
    b.box((cx,-2,cz),(5,.6,8),STEEL)
    for dx in [-2,2]:
        for dz in [-2,2]: b.beam((cx+dx,-3,cz+dz),(cx+dx,cy-2,cz+dz),.45,STEEL)
    for yy in [-2,4,10,16,22]:
        b.beam((cx-2,yy,cz-2),(cx+2,yy,cz-2),.32,STEEL)
        b.beam((cx-2,yy,cz+2),(cx+2,yy,cz+2),.32,STEEL)
        b.beam((cx-2,yy,cz-2),(cx-2,yy+3,cz+2),.26,STEEL)
    b.box((cx,cy-1,cz+1.8),(5,2,4),STEEL)
    b.cyl((cx,cy,cz+.4),2,2,STEEL,24)
    verts=[]; faces=[]; n=64
    start,end=(25,335) if damaged else (0,360)
    for ir in range(9):
        r=.7+16.3*ir/8
        for ia in range(n+1):
            a=math.radians(start+(end-start)*ia/n)
            verts.append((cx+r*math.cos(a),cy+r*math.sin(a),cz-.020*r*r))
    for ir in range(8):
        for ia in range(n):
            i=ir*(n+1)+ia; faces.append((i,i+1,i+n+2,i+n+1))
    # A closed thin shell keeps normals unambiguous through the mirrored
    # station-to-FBX conversion and Unity's one-sided material rendering.
    nv=len(verts)
    shell=faces+[tuple(nv+i for i in reversed(f)) for f in faces]
    border=list(range(n+1))+[ir*(n+1)+n for ir in range(1,9)]+list(range(8*(n+1)+n-1,8*(n+1)-1,-1))+[ir*(n+1) for ir in range(7,0,-1)]
    for i,a in enumerate(border):
        other=border[(i+1)%len(border)]
        shell.append((a,other,other+nv,a+nv))
    b.solid(verts+[(x,y,z+.12) for x,y,z in verts],shell,WHITE)
    for angle in range(30 if damaged else 0,331 if damaged else 360,30):
        a=math.radians(angle)
        b.beam((cx+.7*math.cos(a),cy+.7*math.sin(a),cz),
               (cx+17*math.cos(a),cy+17*math.sin(a),cz-5.8),.18,STEEL)
    tip=(cx+1.8,cy-1.3,cz-9) if damaged else (cx,cy,cz-11)
    b.beam((cx,cy,cz),tip,.35,STEEL)
    b.cyl(tip,.7,.65,ORANGE if damaged else GRAY,16)
    for angle in [90,210,330]:
        a=math.radians(angle)
        b.beam((cx+15*math.cos(a),cy+15*math.sin(a),cz-4.5),tip,.15,STEEL)
    b.box((cx,10.5,cz-1),(3,.6,.25),ORANGE if damaged else GRAY)
    parts['MainA']=b
    return parts


def preview_parts():
    b=Geometry()
    b.box((0,0,.12),(2.86,1.96,.21),GRAY)
    b.frame((0,0,-.005),2.86,1.96,.075,.055,STEEL)
    return {'PanelPlaceholder':b}

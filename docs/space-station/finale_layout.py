"""Shared SL-1 finale exterior, in station XYZ metres. No gameplay tuning."""
from comms_layout import Geometry, WHITE, GRAY, STEEL, ORANGE, DARK, CYAN

REVISION = 2
COMMAND = (297, 0, 0)
RELEASE = (253, -17, -12)
WINDOW_Z = .12
WINDOW_REAR_Z = -.20
GLASS = 10

def command_parts():
    """The actual pressure cabin, used unchanged by the station and playable view.

    Local coordinates are Unity metres at COMMAND; +Z points along the spine.
    The console's aft edge is Z=-1.16; its forward edge touches the sill at -.20.
    """
    parts={}; g=Geometry()
    # Double-sided solids form the pressure boundary, no separate large outer box.
    for y in [-.15,3.12]: g.box((0,y,-2.85),(5.86,.30,6.2),WHITE)
    for x in [-2.8,2.8]: g.box((x,1.48,-2.85),(.28,3.0,6.2),WHITE)
    # Rear wall with a real hatch opening into the axial transfer neck.
    for x in [-1.94,1.94]: g.box((x,1.48,-5.94),(1.72,3.0,.28),WHITE)
    g.box((0,2.78,-5.94),(2.16,.44,.28),WHITE)
    g.box((0,.08,-5.94),(2.16,.16,.28),STEEL)
    g.frame((0,1.38,-5.94),2.22,2.66,.13,.40,STEEL)
    for z in [-5.55,-3.65,-1.65]:
        for x in [-2.60,2.60]: g.box((x,1.48,z),(.16,2.94,.20),STEEL)
        for y in [.07,2.92]: g.box((0,y,z),(5.25,.14,.20),STEEL)
    for x in [-2.1,2.1]:
        g.box((x,.018,-2.85),(.045,.02,5.85),ORANGE)
        g.box((x,2.92,-2.85),(.13,.06,5.85),DARK)
        for z in [-4.75,-2.75,-.75]: g.box((x,2.88,z),(.10,.025,.85),6)
    for x in [-2.52,2.52]:
        for y in [.82,1.70]:
            g.beam((x,y,-5.4),(x,y,-.38),.045,ORANGE)
            for z in [-5.2,-3.7,-2.2,-.6]: g.box((x,y,z),(.10,.13,.06),STEEL)
    for x in [-2,-1,0,1,2]:
        for z in [-5,-3.9,-2.8,-1.7,-.6]: g.box((x,.012,z),(.94,.024,1.04),GRAY)
    parts['CommandCabin']=g

    g=Geometry()
    # One continuous aperture: 5.0 x 1.70m, deep reveal and bolted compression rim.
    g.box((0,.44,.12),(5.86,1.10,.64),WHITE)
    g.box((0,2.96,.12),(5.86,.40,.64),WHITE)
    for x in [-2.68,2.68]: g.box((x,1.87,.12),(.50,1.92,.64),WHITE)
    g.frame((0,1.87,.10),5.22,1.94,.10,.62,STEEL)
    g.frame((0,1.87,-.225),5.02,1.74,.027,.045,DARK)
    g.frame((0,1.87,.445),5.16,1.88,.08,.055,GRAY)
    for x in [-2.48,-1.66,-.83,0,.83,1.66,2.48]:
        for y in [1,2.74]: g.bolt(x,y,-.24,.022)
    for x in [-2.55,2.55]:
        for y in [1.28,1.87,2.46]: g.bolt(x,y,-.24,.022)
    g.box((0,2.88,-.22),(4.96,.045,.025),ORANGE)
    # Sill flange and two ribs physically join console and pressure wall.
    g.box((0,.965,-.13),(2.62,.07,.14),STEEL)
    for x in [-1.13,1.13]: g.beam((x,.18,-.20),(x,.86,-.62),.09,STEEL)
    parts['ObservationCompressionFrames']=g
    g=Geometry(); g.box((0,1.87,.12),(4.98,1.70,.045),GLASS)
    parts['ObservationGlass']=g

    g=Geometry()
    for x in [-2.55,2.55]:
        for z in [-4.8,-3.7,-2.6,-1.5,-.4]:
            g.box((x,1.34,z),(.16,.88,.94),WHITE)
            for y in [.97,1.71]: g.bolt(x*.97,y,z-.35,.012)
        for y in [.57,2.37]:
            g.box((x,y,-2.65),(.15,.22,5.1),GRAY)
            g.box((x,y+.13,-2.65),(.10,.045,5.05),STEEL)
    parts['SystemsRacks']=g

    g=Geometry(); g.box((0,.46,-.64),(2.45,.90,.82),GRAY)
    g.box((0,.95,-.68),(2.54,.09,.96),WHITE)
    for x in [-1.15,1.15]:
        g.box((x,.45,-.65),(.12,.94,.85),STEEL)
        g.box((x,.50,-1.085),(.055,.48,.015),ORANGE)
    for x in [-.74,.74]:
        g.frame((x,.45,-1.06),.60,.56,.035,.045,STEEL)
        g.box((x,.45,-1.054),(.53,.49,.025),WHITE)
        for dx in [-.24,.24]:
            for y in [.23,.67]: g.bolt(x+dx,y,-1.08,.013)
    g.box((0,.85,-1.17),(2.60,.10,.10),STEEL)
    parts['ConsoleChassis']=g
    g=Geometry()
    # Leave the right-hand module free for the main disconnect and its rails.
    for x in [-.78,1.04]:
        g.box((x,1.002,-.67),(.40,.07,.61),DARK)
        for i in range(3):
            g.box((x-.12+i*.12,1.048,-.56),(.075,.015,.13),CYAN if i<2 else ORANGE)
            g.box((x-.12+i*.12,1.048,-.80),(.075,.015,.12),STEEL)
    parts['ConsoleIndicators']=g
    g=Geometry()
    # The entire switch assembly includes its fixed casing, track and stop lands.
    g.box((.65,1.18,-.55),(.37,.64,.19),GRAY)
    g.box((.65,1.18,-.66),(.27,.51,.045),DARK)
    for x in [.505,.795]:
        g.box((x,1.18,-.70),(.035,.53,.04),STEEL)
        for y in [.92,1.44]: g.bolt(x,y,-.73,.012)
    g.box((.65,1.35,-.705),(.21,.075,.02),ORANGE)
    g.box((.65,1.01,-.705),(.21,.045,.02),CYAN)
    # Horizontal safety pin socket at exactly the original 60% pick point.
    g.box((.30,1.3598,-.59),(.17,.16,.16),GRAY)
    g.ring((.30,1.3598,-.68),.055,.031,.026,STEEL,24)
    g.box((.44,1.3598,-.60),(.10,.20,.10),ORANGE)
    parts['SwitchAndSafetyPinHousing']=g
    return parts

def station_geometry(g, anchor, bay=False):
    """Unity face coordinates -> station coordinates; cameras face +X / -Y."""
    result = Geometry()
    result.v = [(anchor[0]-x, anchor[1]-z, anchor[2]+y) if bay else
                (anchor[0]+z, anchor[1]-x, anchor[2]+y) for x,y,z in g.v]
    result.f=list(g.f); result.m=list(g.m)
    return result

def exterior_parts():
    parts={}
    g=Geometry()
    # The axial transfer tunnel reaches the cabin rear hatch, then the actual
    # playable pressure shell is the station's outer wall. No oversized proxy.
    for x in [-1.30,1.30]: g.box((x,1.38,-12.40),(.26,2.76,13.2),WHITE)
    for y in [.06,2.70]: g.box((0,y,-12.40),(2.86,.26,13.2),WHITE)
    for z in [-18.8,-14.8,-10.8,-6.35]: g.frame((0,1.38,z),2.98,2.98,.15,.24,STEEL)
    # Four load paths run continuously from the primary truss to the cabin collar.
    for x in [-1,1]:
        for y in [-1,1]:
            g.beam((x*8,y*8,-22),(x*2.87,1.48+y*1.62,-5.94),.24,STEEL)
    for x in [-2.55,2.55]:
        g.beam((x,-.23,-5.94),(x,-.23,.50),.14,STEEL)
        g.beam((x,3.28,-5.94),(x,3.28,.50),.14,STEEL)
    for x in [-3.05,3.05]:
        g.beam((x,-.12,-.4),(x,-.12,33),.20,STEEL)
        g.box((x,-.12,.45),(.35,.35,.50),ORANGE)
    parts['CommandSpineConnection']=station_geometry(g,COMMAND)
    for name,geometry in command_parts().items():
        parts[name]=station_geometry(geometry,COMMAND)
    g=Geometry()
    # Release alcove is connected to the spine by a short, diagonal structural saddle.
    for x in [-3.3,3.3]:
        g.beam((x,-1.5,-1),(x,5,-9),.42,STEEL)
        g.box((x,0,1),(.4,4,2.6),WHITE)
    for x in [-1.8,1.8]:
        g.box((x,-.9,2),(.5,.5,3),STEEL)
        g.box((x,-.9,4),(.8,.8,1),ORANGE)
    parts['FixedReleaseSaddle']=station_geometry(g,RELEASE,True)
    g=Geometry()
    # Empty construction pallet, isolated services, no inhabited pressure volume.
    for x in [-18,18]:
        for y in [-16,6]:
            g.beam((x,y,7),(x,y,38),.65,ORANGE)
    for z in [7,17,27,38]:
        for y in [-16,6]: g.beam((-18,y,z),(18,y,z),.55,STEEL)
        for x in [-18,18]: g.beam((x,-16,z),(x,6,z),.55,STEEL)
    for x in [-18,18]:
        for a,b in [(7,17),(17,27),(27,38)]:
            g.beam((x,-16,a),(x,6,b),.4,STEEL)
    for x in [-1.8,1.8]: g.box((x,-.9,6),(.8,.8,1.5),ORANGE)
    g.box((-12,-10,22),(5,4,8),GRAY)
    g.beam((-18,6,17),(-14,3,23),.5,ORANGE)
    parts['JettisonConstructionPallet']=station_geometry(g,RELEASE,True)
    return parts

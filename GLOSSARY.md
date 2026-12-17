# Last Coordinate

The sharpshooter's fight: the mech, the shots it fires, and the bodies those shots meet.

## Language

**MC**:
The pilot of the mech.
_Avoid_: player

**Mech**:
The body the MC moves and aims.
_Avoid_: character, avatar

**Drawn circle**:
The visible circle of a shot or a body.
_Avoid_: sprite, draw size

**Hit**:
The drawn circle of a shot touching a body along the shot's path. The first body along the path is the one that is hit.
_Avoid_: collider, hitbox

**Hit radius**:
The circle in which a shot meets a body. On a direct-hit shot it is the same circle the shot draws.
_Avoid_: collider, hitbox

**Direct-hit shot**:
A shot that damages the body it hits. Cannon fire, minigun fire, and sniper fire are direct-hit shots.
_Avoid_: bullet

**Explosive shot**:
A shot that deals its damage in a blast when it goes off. It goes off on the first body its drawn circle touches along its path. A rocket that touches nothing goes off at its detonation range. Bolter shells and rockets are explosive shots.
_Avoid_: area damage

**Travel range**:
How far a shot flies before it is removed.
_Avoid_: range, detonation range

**Detonation range**:
How far from the mech a rocket is aimed to explode.
_Avoid_: travel range

**Pierce**:
How many extra bodies one shot damages after the first. One shot never damages the same body twice.
_Avoid_: penetration

**In view**:
Inside the camera's rectangle.
_Avoid_: on screen

**Boss**:
The single heavy hostile body. Only one is alive at a time.
_Avoid_: elite

**Boss attack**:
A telegraphed threat that can reach the mech at cannon range.
_Avoid_: contact

**Brand**:
A boss attack that marks the ground where the mech is standing, then hurts the mech if it is still inside.
_Avoid_: fan, contact

**Fan**:
A boss attack that fires a wedge of shots toward where the mech was standing.
_Avoid_: brand

**Boss bar**:
The health mark drawn above the boss for as long as the boss is alive.
_Avoid_: elite bar, the mech's HP

**Elite**:
A heavy hostile body that is not the boss. More than one can be alive.
_Avoid_: boss

**Elite bar**:
The small health mark drawn under an elite for as long as that elite is alive.
_Avoid_: boss bar

**Dash**:
A short shove of the mech along its current walk. It grants no invulnerability, and another dash cannot begin until a second has passed.
_Avoid_: blink, teleport, dodge

**Fuel**:
The store a dash spends. It refills on its own, and no upgrade changes it.
_Avoid_: stamina

**Hurt lockout**:
The brief moment after a hit when further damage does not land.
_Avoid_: invulnerability, i-frames

**Overdrive**:
The sharpshooter's brief surge of damage, fire rate, and speed.
_Avoid_: dash

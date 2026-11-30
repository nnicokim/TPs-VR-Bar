# Créditos de modelos 3D — TP VR Bar

## Personas (clientes del bar)

**En uso:** Microsoft Rocketbox Avatar Library (17 avatares realistas). **De respaldo:** Low Poly People (si se borra la
carpeta de Rocketbox, *Agregar clientes a la escena* vuelve a usarlas).

| Pack | Autor | Licencia | Descarga |
|---|---|---|---|
| Microsoft Rocketbox Avatar Library: Female_Adult_03, 04, 05, 07, 08, 11, 13, Female_Party_02, Male_Adult_02, 03 (Don Julio), 04, 06, 07, 09, 11, 12, 20 | Microsoft | MIT (texto en `VR-Bar-Game/Assets/Models/PeopleRealistic/LICENSE_Rocketbox.md`) | https://github.com/microsoft/Microsoft-Rocketbox |

Texto de crédito:

```
Microsoft Rocketbox Avatar Library — Copyright (c) 2020 Microsoft — MIT License
```

Las texturas originales (TGA 2048) se reducen a 1024 (JPG/PNG) para el celular; los FBX quedan sin cambios.
Los originales y las vistas previas quedan en `Modelos_Originales/Rocketbox/` (fuera de git).

### Low Poly People (respaldo)

| Pack | Autor | Licencia | Descarga |
|---|---|---|---|
| Low Poly People (18 personajes riggeados, ~1200 tris c/u) | David Jalbert | CC BY 4.0 (assets) / MIT (código) | https://davidjalbert.itch.io/low-poly-people |

Texto de crédito:

```
"Low Poly People" by David Jalbert (https://davidjalbert.itch.io/low-poly-people), licensed under CC BY 4.0
```

## Cómo se usaron

El zip original (`low-poly-people.zip`, 3.2 MB) se guarda en `Modelos_Originales/` (fuera de git).
En `VR-Bar-Game/Assets/Models/People/` quedan solo los FBX y las texturas de paleta:

- `Fat/`, `Normal/`, `Strong/`: FBX por tipo de cuerpo (hombre y mujer, variantes a/b/c).
- `Textures/`: 9 paletas de color de 64x64.
- `Materials/`: un material URP Simple Lit por paleta (con GPU Instancing).
- `Prefabs/`: un prefab por personaje (en Play cada cliente toma una paleta al azar).

La configuración se aplica con **Tools > Bar VR > Configurar Personas Low Poly**
(`Assets/Scripts/Editor/PeopleSetup.cs`). No se modificó la geometría de los modelos.

**Animaciones:** no se usó ninguna animación de terceros. Caminar, sentarse, tomar, gesticular y mirar se generan por
código sobre el rig Humanoid (`Assets/Scripts/Personas/PatronBody.cs`); ver `PERSONAS.md`.

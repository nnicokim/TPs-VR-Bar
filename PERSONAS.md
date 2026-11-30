# Clientes del bar (personas realistas)

Los clientes ya no están solo "fuera de campo": se ven entrar, acercarse a la barra a pedir, esperar su pedido
mirando al barman, tomar, charlar en las mesas e irse en el cierre. La barra es solo para pedir: nadie se queda
sentado ahí salvo Don Julio, el habitué. Están enganchados a los actos de *La última ronda*
(`OrderManager`), así que la gente acompaña lo que pasa en la noche.

## Cómo se ve en cada acto

| Acto | Qué hacen los clientes |
|---|---|
| **Esperando** | Solo está **Don Julio**, el habitué, en la barra con su vaso. |
| **Apertura** | Cada vez que suena la puerta de entrada (un pedido) entra un cliente, camina hasta la barra y se queda **de pie** entre las banquetas, frente a las canillas, **mirando al barman mientras espera**. Al servirle recibe la jarra (cerveza) o el vaso (trago), toma un trago y se va a una mesa. |
| **Hora pico** | Al empezar entra un grupo de 3 que va a una mesa; algunos de los que piden vienen acompañados. Los servidos se van a las mesas (con sus amigos si los tienen) o a un grupo de pie. En las mesas toman, charlan (gestos, se miran) y a veces miran al barman. |
| **Cierre** | Se levantan y se van de a uno por la puerta (se abre cuando llega alguien). Don Julio se queda: si se le sirve la última, la toma y se va; si se elige *Cerramos*, se va enseguida. El bar queda vacío para el final. |

## Las personas

17 avatares realistas de la **Microsoft Rocketbox Avatar Library** (MIT): 8 mujeres, 8 hombres y Don Julio
(`Male_Adult_03`, el señor canoso de saco). Ver `CREDITOS_MODELOS.md`.

- **Triángulos:** ~6.700–9.900 por persona de cerca. Unity genera al importar niveles de detalle (Mesh LOD, 8–11 niveles),
  y los clientes usan un nivel más simple de lo normal (`meshLodBias = 1`).
- **Presupuesto:** el bar ya dibuja ~500k triángulos. Meta recomienda 750k–1M por cuadro para un casco medio
  (Quest 2) y 350k–500k para uno más viejo. Con **12 clientes como máximo** (`maxPatrons`) se agregan como mucho
  ~100–150k, así que el total queda por debajo de 750k. Para un celular más modesto conviene bajar `maxPatrons` a 6–8
  y revisar el escenario (las botellas del estante y los muebles ya son la mayor parte).
- **Texturas:** 1024 (color, normal y opacidad para pelo y pestañas, con Alpha Clipping), materiales URP Lit.
- **Alturas:** mujeres 1,62–1,76 m, hombres 1,72–1,90 m.
- **Bebida en la mano:** la palma toma el asa; la jarra o el vaso quedan del lado de adentro de la mano, derechos.
- **Barra:** los que piden se paran un paso atrás de las banquetas (no las atraviesan). Don Julio se sienta de costado,
  mirando al barman, para que las rodillas no entren en la barra.

## Pizarra

La pizarra muestra **solo los tragos pedidos**, sin nombres: el barman no sabe para quién es cada uno
(`OrderBoard.SetLines`; la nota al servir dice el trago, no el cliente).

## Qué agrega a la escena

| Dónde | Qué |
|---|---|
| `Clientes (Low Poly People)` | `BarPatrons`: crea a los clientes al dar Play. Tiene los 17 prefabs realistas, la jarra y el vaso que llevan en la mano (copias de *Bar/Drinks*). El nombre del objeto quedó de la primera versión. |
| `Assets/Models/PeopleRealistic/` | Un folder por avatar (FBX, texturas, materiales) y `Prefabs/`. |
| `Assets/Models/People/` | Low Poly People (respaldo). |

La escena no cambia en el Editor: los clientes aparecen recién en Play.

## Scripts (`Assets/Scripts/Personas/`)

| Script | Qué hace |
|---|---|
| `PatronBody` | El cuerpo: pose **procedural** sobre el rig Humanoid (músculos con `HumanPoseHandler`), sin clips ni Animator Controller. Capas: parado / sentado, caminata (piernas, brazos, balanceo), sostener la bebida y llevarla a la boca, gestos al hablar, respiración y mirada (cuello, cabeza y torso hacia un punto). Calibra solo dónde quedan los pies y la cola para apoyarlos en el piso o el asiento. |
| `Patron` | El comportamiento: entrar, ir a su lugar, sentarse / pararse, esperar el pedido, tomar, charlar con el de al lado, mirar al barman, cambiarse de lugar e irse. Espera si el participante está en su camino. |
| `BarPatrons` | El manager: lugares (3 lugares de pie en la barra para pedir, banquetas de las mesas, dos grupos de pie y la banqueta de Don Julio), llegadas con la puerta, a quién le toca cada bebida servida (al que llegó primero), cierre y Don Julio. Altura al azar y, con las Low Poly People, una paleta distinta por persona. |
| `BarNav` | Navegación sin NavMesh: obstáculos (mesas, banquetas, pool, barra, dardos, arcade y **los puntos de teletransporte**) y un grafo de visibilidad entre pasillos. |

Las banquetas a menos de 0,9 m de un punto de teletransporte quedan libres (por ejemplo, la de la ventana), y nadie
camina por encima de un aro: el participante nunca aparece dentro de un cliente.

## Herramientas de Editor (`Assets/Scripts/Editor/`)

- **Tools → Bar VR → Configurar Personas Realistas** (`RealisticPeopleSetup`): texturas, materiales URP, rig Humanoid, Mesh LOD y prefabs de Rocketbox.
- **Tools → Bar VR → Configurar Personas Low Poly** (`PeopleSetup`): lo mismo para las Low Poly People (respaldo).
- **Tools → Bar VR → Agregar clientes a la escena** (`PatronsSetup`): crea o actualiza `Clientes (Low Poly People)` y guarda la escena.

Ya se corrieron; quedan por si hace falta rearmar. Se pueden borrar como los menús de las etapas.

## Rendimiento (Cardboard)

- Ver *Las personas* (triángulos y presupuesto). Sin sombras proyectadas, iluminación por light probes.
- La pose se recalcula a 30 Hz si la persona se ve y a 4 Hz si no.
- Como mucho 12 clientes a la vez (`maxPatrons`). Si el celular sufre, bajar ese número o `companionChance` / `rushGroupSize`.

## Qué cubre de la consigna

| Eje | Dónde está |
|---|---|
| **Significado** | Los pedidos tienen una cara: alguien entra, se sienta frente al barman, lo mira y recibe lo que se le sirvió. El bar se llena en la hora pico y se vacía en el cierre; Don Julio se queda hasta la decisión. |
| **Ofrecimientos** | El que espera está de pie en la barra mirando al barman (dice "falta lo mío"); al servirle aparece la bebida en su mano y se va. |
| **Flow** | La gente acompaña la curva de la noche: pocos en la apertura, lleno en la hora pico, vacío en la descompresión. |
| **Animación** | Caminar, sentarse y levantarse, tomar, gesticular, mirar: todo procedural, sin clips. |

# RPG Maker XP Plus — rapport d'audit

- Racine : `C:\Users\Pavilion\Documents\RPGXP\Project1`
- Version probable : **RPGXP 1.03 (Game.rxproj)**
- Fichiers : 20
- Fichiers RXDATA : 16
- Taille totale : 768409 octets
- Mode : lecture seule pour les fichiers du projet

## Diagnostics
- Version déduite des métadonnées : RPGXP 1.03 (Game.rxproj).
- Les fichiers du projet ont été ouverts en lecture seule pour le calcul de l'inventaire.
- Game.ini référence RGSS104E.dll ; présence locale non vérifiée par cet outil.
- Dossier Graphics présent ; la présence du RTP externe n'est pas déduite de ce seul dossier.

## Inventaire
| Chemin | Taille (octets) | SHA-256 | Type | Diagnostic |
|---|---:|---|---|---|
| `Game.exe` | 69632 | `0ED9B5139EDB0AD0F0F4B5B88DD0265DDBF56D36D6F173D6A22F3B23E8212E22` | Exécutable | Binaire ; aucune exécution effectuée. |
| `Game.ini` | 104 | `6864FE5FAB46C888446CC647CABA399520DC90D284CB8B9FE447B4FC0D4D0750` | Configuration INI | Configuration textuelle. |
| `Game.rxproj` | 10 | `15E5D5C2C5445DFD58D4D8B3D439A0CC316A79FC35D04E9573ACDFC83563373C` | Projet RPG Maker XP | Métadonnées du projet. |
| `Project1.zip` | 192520 | `31E0F902E78A487EE19081C60D3CC174E4AD0F78B74260D1B9F320BCD4BE120A` | ZIP | Inventorié ; contenu non interprété. |
| `Data\Actors.rxdata` | 10981 | `16927DC078FEE1B5B22EF83FFD437CE932FDDFDBFBB697457970FF34A25E8068` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Animations.rxdata` | 136420 | `55C254FC6087BA30BD515546F1DF9F92FA47C5E00F66325F3A550DDCDD4F513B` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Armors.rxdata` | 4303 | `B9E81A53B0E2D858E4C1EE3AFF8AFE0FE330D9529BEFB9DABB707AE5308E87F5` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Classes.rxdata` | 2217 | `1F059268FC7444C702B93C11A4CEA3A2E703DA01E0EC143931F4C645A3CD7249` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\CommonEvents.rxdata` | 132 | `A645FD83F651873E3F807C8B002523F3A140BF0E7BA5BFABDAA805A40723FE5F` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Enemies.rxdata` | 10715 | `BED2CC168C868F56BEB1C7450E8F0B0FFEB7FF3A54A69B10AFF8D1604392EE66` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Items.rxdata` | 5974 | `9C664F0131D1A9CE6FEAF6ED6D828A421F1F045DD7F48611DE2D2BBCCC689C40` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Map001.rxdata` | 2045 | `77539C2EF77DF5087EB839DE2A1A749AED72F50720498385DE5BF3E2626FE151` | RXDATA / Ruby Marshal | Marshal 4.8 valide ; racine Object ; types : Array=1, False=2, Fixnum=8, Hash=1, Object=3, String=2, Symbol=17, Symbol reference=4, User-defined data=1 ; références : 0 objet(s), 4 symbole(s). Structures sans interprétation spécifique : Données personnalisées Ruby (u) « Table » : charge utile conservée sans désérialisation spécifique. |
| `Data\MapInfos.rxdata` | 102 | `040A47D5A080C73202B28610B5166598380CACEFBE4581B8FDB4AA66FE939991` | RXDATA / Ruby Marshal | Marshal 4.8 valide ; racine Hash ; types : False=1, Fixnum=5, Hash=1, Object=1, String=1, Symbol=7 ; références : 0 objet(s), 0 symbole(s). |
| `Data\Scripts.rxdata` | 110229 | `CD7FD97FAFD0D42CDC62217AFA1BCACE3FEF6B410C1B4603BE478F1BB7D549BE` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Skills.rxdata` | 14570 | `C07274DA6491CFF910DC797ECD111AA47BBD0CDC02C38A5C015C4A8E0713DA4D` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\States.rxdata` | 2259 | `698B234C7F064F430241CF660483A9FDA8582859B975DE98395FE02D8CE1B323` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\System.rxdata` | 2063 | `7EB2179597DE11A1AA5C372178ABA00603F3F99A47467DC293239C487FABCE50` | RXDATA / Ruby Marshal | Marshal 4.8 valide ; racine Object ; types : Array=5, Fixnum=72, Nil=2, Object=22, String=159, Symbol=70, Symbol reference=84 ; références : 0 objet(s), 84 symbole(s). |
| `Data\Tilesets.rxdata` | 194436 | `F41A8BCF3F06FFEC71A0932570D07F6B2D3CB86966A5CEFCBC838579A835AB60` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Troops.rxdata` | 5684 | `CCC08CCF5A9215CE19346EE9E56257B25C7346DC008DF8801A557779ACA06DB7` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |
| `Data\Weapons.rxdata` | 4013 | `A619689ABC9C5C151FCEF44C328AA13639EC14CDF869DCF823D28E014567B84C` | RXDATA / Ruby Marshal | Signature 04 08 reconnue ; structure non analysée par le lecteur ciblé. |

> Le lecteur décode la structure Marshal 4.8 de System.rxdata, MapInfos.rxdata et Map001.rxdata sans instancier de classes Ruby ni écrire dans le projet. Les autres RXDATA sont seulement identifiés par leur en-tête.

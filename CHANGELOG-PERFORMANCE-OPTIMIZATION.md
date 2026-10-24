# Optimisations de rendu — 2026-10-23

## MapCanvas

- Chunks de rendu agrandis de 16×16 à 32×32 tuiles pour diminuer le nombre de visuels WPF.
- Chunks hors écran détachés de l'arbre visuel mais conservés dans un cache borné (128 entrées par couche) afin d'éviter les reconstructions répétées en panoramique.
- Chunks vides mis en cache pour éviter les rescans répétés des zones transparentes.
- Retrait de la stratégie qui changeait `BitmapCache.RenderAtScale` aux seuils de zoom : ces changements peuvent invalider et reconstruire les caches et créer des saccades pendant le zoom.
- Les caches statiques d'images et de motifs d'autotiles ne sont plus vidés à chaque changement de carte ; ils sont désormais bornés (256 bitmaps et 32 jeux de motifs).
- Aucune modification au format de carte ou aux données de sérialisation.

## Vérification

La compilation et le profilage WPF n'ont pas pu être exécutés ici car le SDK .NET n'est pas installé. Tester sous Windows en build Release sur une petite carte, une grande carte et une carte avec de nombreux autotiles. Comparer chargement initial, zoom/dézoom répété et panoramique prolongé ; surveiller les allocations et la mémoire privée.

# Plan de telemetría del Lab 13

Los nombres usan snake_case en español y se mantienen estables para conservar las series históricas. Los eventos personalizados requieren aceptación de Analytics y omiten datos personales. Los perfiles de prueba se distinguen con identificadores seudónimos de laboratorio.

| Evento | Parámetros | Momento |
|---|---|---|
| juego_iniciado | Ninguno | Arranque con Analytics autorizado |
| tutorial_completado | segundos Integer | Primera finalización guardada |
| primer_combate_iniciado | Ninguno | Primer combate confirmado |
| combate_iniciado | nivel_rival Integer | Combate aceptado por el servidor |
| combate_ganado | heroe String, nivel_rival Integer, turnos Integer | Victoria confirmada |
| combate_perdido | heroe String, nivel_rival Integer, turnos Integer | Derrota confirmada |
| tienda_abierta | origen String | Jugador abre el catálogo |
| personaje_comprado | heroe String, moneda String, precio Integer | Compra nueva y aceptada |
| compra_fallida_sin_fondos | heroe String, faltante Integer | Rechazo de saldo confirmado |

El embudo sigue juego iniciado, tutorial, primer combate y compra. El reporte compara victorias y derrotas por héroe y nivel del rival. Tasa de victoria = victorias / (victorias + derrotas).

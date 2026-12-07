"""Pruebas reproducibles sobre un doble HTTP local, sin cuentas ni servicios externos."""
from concurrent.futures import ThreadPoolExecutor
from http.client import RemoteDisconnected
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import math
from statistics import mean, median
from threading import Barrier, Lock, Thread
from time import perf_counter, sleep
from urllib.request import Request, urlopen


class Estado:
    def __init__(self):
        self.oro = 500
        self.heroes = set()
        self.recibos = {}
        self.lock = Lock()

    def operar(self, accion, operacion):
        with self.lock:
            if operacion in self.recibos:
                previo, saldo = self.recibos[operacion]
                return {"ok": previo == accion, "repetida": previo == accion, "oro": saldo}
            if accion == "compra" and self.oro >= 500 and "Guerrero" not in self.heroes:
                self.oro -= 500
                self.heroes.add("Guerrero")
            elif accion == "combate" and "Guerrero" in self.heroes:
                self.oro += 150
            else:
                return {"ok": False, "repetida": False, "oro": self.oro}
            self.recibos[operacion] = (accion, self.oro)
            if len(self.recibos) > 20:
                del self.recibos[next(iter(self.recibos))]
            return {"ok": True, "repetida": False, "oro": self.oro}


def concurrente(cantidad, ejecutar):
    barrera = Barrier(cantidad)

    def enviar(i):
        barrera.wait(timeout=15)
        inicio = perf_counter()
        valor = ejecutar(i)
        return valor, (perf_counter() - inicio) * 1000

    with ThreadPoolExecutor(max_workers=cantidad) as pool:
        return list(pool.map(enviar, range(cantidad)))


def registrar(casos, resultados):
    latencias = sorted(t for _, t in resultados)
    errores = sum(not respuesta["ok"] for respuesta, _ in resultados)
    print(f"{casos}: n={len(latencias)}, media={mean(latencias):.2f} ms, "
          f"mediana={median(latencias):.2f} ms, p95={latencias[math.ceil(len(latencias)*.95)-1]:.2f} ms, "
          f"máximo={max(latencias):.2f} ms, errores={errores}")


def main():
    perfiles = {str(i): Estado() for i in range(50)}
    perfiles.update({f"carrera-{i}": Estado() for i in range(20)})
    perfiles["red"] = Estado()
    perfiles["repetir"] = Estado()

    class Servicio(ThreadingHTTPServer):
        request_queue_size = 100

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def do_POST(self):
            cuerpo = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            estado = perfiles[cuerpo["perfil"]]
            if cuerpo["latencia"]:
                sleep(cuerpo["latencia"] / 1000)
            salida = estado.operar(cuerpo["accion"], cuerpo["id"])
            if cuerpo["perder"]:
                return
            respuesta = json.dumps(salida).encode()
            self.send_response(200)
            self.send_header("Content-Length", str(len(respuesta)))
            self.end_headers()
            self.wfile.write(respuesta)

    with Servicio(("127.0.0.1", 0), Handler) as server:
        hilo = Thread(target=server.serve_forever, daemon=True)
        hilo.start()
        url = f"http://127.0.0.1:{server.server_port}/operar"

        def ejecutar(perfil, accion, operacion, latencia=0, perder=False):
            datos = json.dumps(dict(perfil=perfil, accion=accion, id=operacion, latencia=latencia, perder=perder))
            request = Request(url, datos.encode(), {"Content-Type": "application/json"})
            with urlopen(request, timeout=15) as response:
                return json.load(response)

        try:
            for i in range(50):
                assert ejecutar(str(i), "compra", "abrir")["ok"]
            for tanda in (1, 2):
                resultados = concurrente(50, lambda i: ejecutar(str(i), "combate", f"combate-{tanda}"))
                registrar(f"Carga local, tanda {tanda}", resultados)
                assert all(r["ok"] for r, _ in resultados)

            for i in range(20):
                perfil = f"carrera-{i}"
                dos = concurrente(2, lambda n: ejecutar(perfil, "compra", f"compra-{n}"))
                assert sum(r["ok"] for r, _ in dos) == 1
                assert perfiles[perfil].oro == 0 and len(perfiles[perfil].heroes) == 1
            print("Carrera local: 20/20 perfiles con un éxito y un rechazo; saldo 0; un héroe.")

            compras = [ejecutar("repetir", "compra", "compra-1") for _ in range(5)]
            combates = concurrente(5, lambda _: ejecutar("repetir", "combate", "combate-1"))
            assert all(x["ok"] for x in compras) and sum(x["repetida"] for x in compras) == 4
            assert all(x["ok"] for x, _ in combates) and sum(x["repetida"] for x, _ in combates) == 4
            assert perfiles["repetir"].oro == 150 and len(perfiles["repetir"].heroes) == 1
            print("Reintento local: compra en serie y combate concurrente, cuatro recibos repetidos por acción.")

            # Tres respuestas se pierden después de aplicar la operación, de forma reproducible.
            plan = [("compra", "red-a"), ("compra", "red-a"), ("compra", "red-a"),
                    *[("combate", "red-b") for _ in range(7)]]
            perdidas = 0
            inicio = perf_counter()
            for i, (accion, operacion) in enumerate(plan):
                try:
                    r = ejecutar("red", accion, operacion, latencia=2000, perder=i in (0, 3, 7))
                    assert r["ok"]
                except RemoteDisconnected:
                    perdidas += 1
            assert perdidas == 3 and perfiles["red"].oro == 150 and len(perfiles["red"].heroes) == 1
            print(f"Red degradada local: {perdidas}/10 respuestas perdidas tras confirmar, "
                  f"2000 ms añadidos por intento, {perf_counter()-inicio:.2f} s de sesión, saldo 150, un héroe.")
        finally:
            server.shutdown()
            hilo.join()


if __name__ == "__main__":
    main()

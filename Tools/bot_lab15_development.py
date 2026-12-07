"""Run the Cloud2026 Lab 15 integration tests against its development environment."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from time import sleep
from urllib.error import HTTPError
from urllib.request import Request, urlopen
from uuid import uuid4

from bot_lab15_local import concurrente, registrar

PROJECT = "88a3d607-604f-4749-8049-ae1620d2ab30"
DEVELOPMENT = "3b5ac280-eb97-4ffb-8f7a-a1287db3f747"
AUTH = "https://player-auth.services.api.unity.com/v1/authentication/anonymous"
CODE = f"https://cloud-code.services.api.unity.com/v1/projects/{PROJECT}/modules/Tienda"
HERO = "HEROE_GUERRERO"


def http(url, headers, payload=None):
    data = None if payload is None else json.dumps(payload).encode()
    request = Request(url, data=data, headers={"Content-Type": "application/json", **headers})
    with urlopen(request, timeout=18) as response:
        return json.load(response)


class Perfil:
    def __init__(self):
        sesion = http(AUTH, {"ProjectId": PROJECT, "UnityEnvironment": "development"}, {})
        self.headers = {"Authorization": f"Bearer {sesion['idToken']}"}
        self.player_id = sesion["userId"]
        hora = self.llamar("HoraDelServidor", {})
        if hora.get("entorno") != DEVELOPMENT:
            raise RuntimeError("El módulo no respondió desde development.")

    def llamar(self, funcion, parametros):
        return http(f"{CODE}/{funcion}", self.headers, {"params": parametros})["output"]

    def comprar(self, operacion):
        return self.llamar("ComprarHeroe", {"idCompra": "COMPRA_GUERRERO", "idOperacion": operacion})

    def combatir(self, operacion):
        return self.llamar("ResolverCombate", {"equipo": [HERO], "idRival": "bandidos", "idOperacion": operacion})

    def estado(self):
        url = (f"https://cloud-save.services.api.unity.com/v1/data/projects/{PROJECT}"
               f"/players/{self.player_id}/protected/items?keys=saldos&keys=inventario")
        valores = {x["key"]: x["value"] for x in http(url, self.headers)["results"]}
        oro = next(x["cantidad"] for x in valores["saldos"]["monedas"] if x["id"] == "ORO")
        return oro, valores["inventario"]["heroes"].count(HERO)


def id_nuevo():
    return str(uuid4())


def es_repetida(respuesta):
    return bool(respuesta["repetida"])


def comprobar_compra(perfil):
    compra = perfil.comprar(id_nuevo())
    if not compra.get("aceptada"):
        raise RuntimeError("Precondición: development no permite comprar el Guerrero.")
    return perfil


def verificar_reintentos():
    perfil = Perfil()
    compra_id = id_nuevo()
    compras = [perfil.comprar(compra_id) for _ in range(5)]
    if not all(x["aceptada"] for x in compras) or sum(map(es_repetida, compras)) != 4:
        raise RuntimeError("El recibo de compra no fue consistente.")
    saldo_tras_compra = perfil.estado()
    if saldo_tras_compra != (0, 1):
        raise RuntimeError("El estado de compra no coincide con el esperado.")
    combate_id = id_nuevo()
    inicial = perfil.combatir(combate_id)
    if not inicial["exito"]:
        raise RuntimeError("La primera pelea no se pudo ejecutar.")
    repetidos = concurrente(5, lambda _: perfil.combatir(combate_id))
    if not all(es_repetida(x) and x["semilla"] == inicial["semilla"] for x, _ in repetidos):
        raise RuntimeError("El recibo de combate no fue consistente.")
    saldo, heroes = perfil.estado()
    if heroes != 1 or saldo != inicial["saldoResultante"]:
        raise RuntimeError("El estado final no coincide con el único combate confirmado.")
    print(f"Development | compra: cuatro recibos repetidos | combate: cinco recibos repetidos | saldo={saldo} | héroes={heroes}")


def verificar_carga():
    perfiles = []
    with ThreadPoolExecutor(max_workers=4) as pool:
        for i in range(0, 50, 4):
            perfiles.extend(pool.map(lambda _: comprobar_compra(Perfil()), range(i, min(50, i + 4))))
            sleep(0.3)

    def combatir(indice):
        try:
            return {"ok": perfiles[indice].combatir(id_nuevo())["exito"]}
        except HTTPError as error:
            return {"ok": False, "codigo": error.code}
        except (OSError, ValueError):
            return {"ok": False, "codigo": "transporte"}

    resultados = concurrente(50, combatir)
    registrar("Development, 50 combates en paralelo", resultados)
    fallos = [r.get("codigo", "rechazo funcional") for r, _ in resultados if not r["ok"]]
    if fallos:
        print(f"Fallos agrupados: {dict((x, fallos.count(x)) for x in set(fallos))}")
        raise RuntimeError("La tanda registró errores.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--escenario", choices=("preflight", "repetir", "carga"), default="preflight")
    args = parser.parse_args()
    if os.environ.get("UGS_PROJECT_ID", "").lower() != PROJECT:
        parser.exit(2, "Configura UGS_PROJECT_ID con el proyecto Cloud2026.\n")
    try:
        comprobar_compra(Perfil())
        print("Development | preflight de catálogo y compra correcto")
        if args.escenario == "repetir":
            verificar_reintentos()
        elif args.escenario == "carga":
            verificar_carga()
    except HTTPError as error:
        parser.exit(1, f"Unity respondió HTTP {error.code}.\n")
    except (RuntimeError, OSError, ValueError, KeyError) as error:
        mensaje = str(error) if isinstance(error, RuntimeError) else type(error).__name__
        parser.exit(1, f"Verificación detenida. {mensaje}\n")


if __name__ == "__main__":
    main()





"""El lock de dependencias debe cubrir y satisfacer requirements.txt.

requirements.lock.txt fija las versiones que ya corren en produccion; si
alguien cambia un rango en requirements.txt sin regenerar el lock, este
test lo detecta antes de que un despliegue instale algo distinto.
"""

from __future__ import annotations

from pathlib import Path

try:
    from packaging.requirements import Requirement
    from packaging.utils import canonicalize_name
except ImportError:  # pragma: no cover - entornos sin "packaging"
    from pip._vendor.packaging.requirements import Requirement
    from pip._vendor.packaging.utils import canonicalize_name

ROOT = Path(__file__).resolve().parents[1]


def _lines(name: str) -> list[str]:
    text = (ROOT / name).read_text(encoding="utf-8")
    return [
        line.strip()
        for line in text.splitlines()
        if line.strip() and not line.strip().startswith("#")
    ]


def _locked() -> dict[str, str]:
    pins: dict[str, str] = {}
    for line in _lines("requirements.lock.txt"):
        req = Requirement(line)
        spec = list(req.specifier)
        assert len(spec) == 1 and spec[0].operator == "==", f"pin no exacto: {line}"
        pins[canonicalize_name(req.name)] = spec[0].version
    return pins


def test_lock_only_contains_exact_pins():
    assert len(_locked()) > 0


def test_every_requirement_is_locked_and_satisfied():
    pins = _locked()
    problems = []

    for line in _lines("requirements.txt"):
        req = Requirement(line)
        name = canonicalize_name(req.name)

        if name not in pins:
            problems.append(f"{req.name}: no esta en requirements.lock.txt")
            continue

        if not req.specifier.contains(pins[name], prereleases=True):
            problems.append(f"{req.name}: lock {pins[name]} no cumple '{req.specifier}'")

    assert not problems, "\n".join(problems)

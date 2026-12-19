using Jandirus.Core.Npc;

namespace Jandirus.Core.World;

// (2026-12-16, o pedido 417) A carta e o detalhe do sistema fazem a mesma intersecao. A gravidade e a dimensao dos mapas fixos vem do catalogo.
public readonly record struct FiltroDeViagem417(int Peso, int Tamanho, int Conteudo)
{
	public bool Aceita(PlanetaNoEspaco p, double gFixo, int ladoFixo)
	{
		if (p.Nome is Yardrat.Nome or Sistemas.NomeDeVampa) return false;
		double g = p.Premade ? gFixo : MundoProcedural.GravidadeDaSeed(p.Seed);
		int faixa = g <= 5 ? 1 : g <= 15 ? 2 : g <= 40 ? 3 : 4;
		if (Peso != 0 && Peso != faixa) return false;
		int lado = p.Premade ? ladoFixo : MundoProcedural.LadoDaGravidade(g);
		if (Tamanho != 0 && Tamanho != (lado < 300 ? 1 : lado <= 500 ? 2 : 3)) return false;
		return Conteudo switch
		{
			0 => true,
			1 => p.Premade ? Bairros.De(p.Nome).Count > 0 : Civilizacao.Tem(p),
			2 => Animais.PlanetaTemFauna(p.Nome),
			3 => !p.Premade && !Civilizacao.Tem(p),
			_ => false
		};
	}
}

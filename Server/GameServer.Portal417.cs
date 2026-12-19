using Jandirus.Core;
using Jandirus.Core.Stats;
namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) O recibo e de uma aba, um personagem e uma zona. A operacao ainda confere seus proprios requisitos.
	private static bool Aceita417(string aba, string cmd) => cmd.StartsWith(aba + ":", StringComparison.Ordinal);

	private void Portal417(ServerPlayer p, string aba, string cmd, Tela412 t, string entrada = "")
	{
		if (p.Assinatura.Length == 0 || p.PersonagemConsumido) return;
		if (aba != "alem" && (p.Ficha.dead || p.Deitado || EstaFundido(p.Id) || NaMente(p) || PosseDoTuffleDe(p.Id) != null))
		{
			t.Linha("Volte de pé, no seu corpo, para seguir a aventura.");
			return;
		}
		if (cmd != "" && !Aceita417(aba, cmd)) return;
		void Add(string chave, string texto)
		{
			if (chave.Length == 0) t.Linha(texto);
			else if (Aceita417(aba, chave)) t.Botao(chave, texto);
		}
		switch (aba)
		{
			case "treino":
				if (cmd != "") AcaoTreino417(p, cmd);
				LinhasTreino417(p, Add);
				break;
			case "alem":
				if (cmd != "") AcaoAlem417(p, cmd);
				LinhasAlem417(p, Add);
				break;
			case "viagem":
				if (cmd != "") AcaoViagem417(p, cmd);
				LinhasViagem417(p, Add);
				break;
			case "campo": Campo417(p, cmd, t); break;
			case "oficina": Oficina417(p, cmd, t, entrada); break;
			case "mesa": Cozinha417(p, cmd, t); break;
		}
	}

#if DEBUG
	private void TestePortal417(Action<bool, string> ok)
	{
		TesteKiInfinito417(ok);
		ok(Aceita417("campo", "campo:coleta") && !Aceita417("alem", "campo:coleta") && !Aceita417("treino", "treinos:"),
			"PORT417.1 uma oferta nao migra de pagina");
		ok(Versao.Numero == 7000 && Versao.Texto == "0.7.0" && Versao.Numero > 6005, "PORT417.2 cliente e servidor na serie 0.7");
	}
#endif
}

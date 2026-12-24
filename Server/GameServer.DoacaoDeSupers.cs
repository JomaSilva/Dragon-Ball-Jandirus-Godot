using Godot;
using Jandirus.Core.Magic;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-08, o pedido 324) A OFERTA DE DAR AS SUPER ESFERAS, de pe pra quem vai receber. O dono: *"uma opcao de dar por vontade
/// propria as super esferas pra uma outra pessoa, entao vc pode pegar elas e dar pra alguem caso queira, transferindo as esferas pra
/// ela"*. Nao e o EMPRESTAR AS SETE (`OfertaDeGuarda`, a procuracao pra quem fala a lingua, em que o desejo continua de quem
/// emprestou): aqui o DONO muda de vez.
/// </summary>
public sealed class OfertaDeDoacao
{
	public string DeConta = "";
	public string DeNome = "";
	public string DeAssinatura = "";
	/// <summary>Os numeros das esferas oferecidas: as que eram de quem deu NA HORA da oferta.</summary>
	public int[] Numeros = [];
	public long Ate;
}

public partial class GameServer
{
	/// <summary>As ofertas de doacao de pe, pela CONTA de quem vai receber -- uma por vez, como as da guarda.</summary>
	private readonly Dictionary<string, OfertaDeDoacao> _ofertasDeDoacao = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// DAR AS SUPER ESFERAS: as que sao de `pl` (de 1 a 7; nao precisa das sete) passam a quem esta AO LADO, se ele aceitar. O MESMO
	/// gesto presencial e de dois lados do emprestar (`TransferirAGuarda`): vivo, os mesmos vizinhos (`QuemPodeGuardarAsSete`), e o
	/// outro responde na janela que abre.
	///
	/// DUAS RECUSAS QUE O EMPRESTAR NAO TEM: quem carrega uma PROCURACAO nao doa o que e de outro (com procuracao de pe, as sete estao
	/// com o porta-voz, e so com ele); e esfera SENDO TOMADA (`_disputasDeSuper`) nao se da -- senao a disputa se fugia dando a esfera
	/// a um amigo.
	/// </summary>
	private void DoarSupers(ServerPlayer pl, string nome)
	{
		if (pl.Ficha.dead) { Avisar(pl, "um morto não dá esferas a ninguém."); return; }

		if (HaProcuracao && QuantasSupersTem(pl.Assinatura) > 0)
		{
			Avisar(pl, $"estas esferas são uma PROCURAÇÃO de {_benefNome} -- procuração não se doa.");
			return;
		}

		SuperEsfera[] minhas = [.. _supers.Where(s => string.Equals(s.Dono, pl.Assinatura, StringComparison.Ordinal))];
		if (minhas.Length == 0) { Avisar(pl, "você não tem nenhuma Super Esfera para dar."); return; }

		if (EsferaEmDisputa(minhas) is { } emDisputa)
		{
			Avisar(pl, $"a Super Esfera {emDisputa} está sendo tomada: espere a disputa acabar para dá-la.");
			return;
		}

		List<ServerPlayer> cands = QuemPodeGuardarAsSete(pl);
		if (cands.Count == 0) { Avisar(pl, "chame quem vai receber para o seu lado (adjacente)."); return; }
		if (nome.Length == 0) { Avisar(pl, "a quem? " + string.Join(", ", cands.Select(o => o.NomeVisto))); return; }

		ServerPlayer? r = AcharNaLista(cands, nome);
		if (r == null)
		{
			Avisar(pl, nome.StartsWith('#') ? "quem você escolheu não está mais ao seu lado." : $"'{nome}' não está ao seu lado.");
			return;
		}

		_ofertasDeDoacao[r.Conta] = new OfertaDeDoacao
		{
			DeConta = pl.Conta,
			DeNome = pl.NomeVisto,
			DeAssinatura = pl.Assinatura,
			Numeros = [.. minhas.Select(s => s.Numero)],
			Ate = NowMs() + PrazoDaOfertaDeGuardaMs,
		};

		AnotarOsNomes(pl, r);
		Avisar(pl, $"você oferece as suas {minhas.Length} Super Esfera(s) a {r.NomeVisto}. Agora é com {r.NomeVisto}.");
		Avisar(r, $"{pl.NomeVisto} quer te DAR {minhas.Length} Super Esfera(s): elas passam a ser suas, de vez. "
				+ $"Responda na janela que abriu, em {PrazoDaOfertaDeGuardaMs / 1000}s.");

		MandarOMenuDoDragao(r, abrir: true, foco: AcoesDoDragao.AceitarDoacao, qual: QualDragao.Super);
	}

	/// <summary>
	/// A RESPOSTA DE QUEM RECEBE. A RE-CHECAGEM DEPOIS DA PERGUNTA e a do emprestar (`ResponderAGuarda`): se alguma das oferecidas
	/// mudou de mao enquanto o outro pensava (tomada numa disputa), ou esta sendo tomada agora, a doacao CAI INTEIRA -- quem aceitou
	/// disse sim a um conjunto, e nao a um pedaco dele.
	/// </summary>
	private void ResponderADoacao(ServerPlayer pl, bool aceitou)
	{
		if (!_ofertasDeDoacao.TryGetValue(pl.Conta, out OfertaDeDoacao? o) || NowMs() > o.Ate)
		{
			_ofertasDeDoacao.Remove(pl.Conta);
			Avisar(pl, "ninguém te ofereceu Super Esfera nenhuma (ou a oferta já venceu).");
			return;
		}
		_ofertasDeDoacao.Remove(pl.Conta);

		ServerPlayer? doador = OnlinePorConta(o.DeConta);

		if (!aceitou)
		{
			Avisar(pl, "você recusa as Super Esferas.");
			if (doador != null) Avisar(doador, $"{NomeNoConvite(doador, pl)} recusou as suas Super Esferas.");   // (2026-12-24, o pedido 484) o nome da oferta
			return;
		}

		if (pl.Ficha.dead) { Avisar(pl, "um morto não recebe esferas."); return; }

		List<SuperEsfera> oferecidas = [.. _supers.Where(s => o.Numeros.Contains(s.Numero))];
		bool aindaDele = oferecidas.Count == o.Numeros.Length
			&& oferecidas.All(s => string.Equals(s.Dono, o.DeAssinatura, StringComparison.Ordinal));
		if (!aindaDele || EsferaEmDisputa(oferecidas) != null)
		{
			Avisar(pl, $"as Super Esferas de {o.DeNome} mudaram de mãos enquanto você pensava. A doação caiu.");
			if (doador != null) Avisar(doador, "as suas Super Esferas mudaram de mãos -- a doação caiu.");
			return;
		}

		foreach (SuperEsfera s in oferecidas)
		{
			s.Dono = pl.Assinatura;
			s.DonoNome = pl.Name;
		}
		SalvarSupers();

		Avisar(pl, $"{o.DeNome} te deu {oferecidas.Count} Super Esfera(s). Agora elas são suas.");
		if (doador != null) Avisar(doador, $"você deu {oferecidas.Count} Super Esfera(s) a {NomeNoConvite(doador, pl)}. Elas não são mais suas.");

		// O dono novo vale pra TODOS, como na guarda: quem olha uma esfera no radar passa a ler o nome de quem recebeu.
		foreach (ServerPlayer p in Jogadores) MandarSupers(p);
		GD.Print($"[super] {doador?.Name ?? o.DeNome} deu {oferecidas.Count} Super Esfera(s) a {pl.Name}");
	}

	/// <summary>O numero da primeira destas esferas que alguem esta TOMANDO agora (`_disputasDeSuper`), ou nulo.</summary>
	private int? EsferaEmDisputa(IEnumerable<SuperEsfera> esferas)
	{
		foreach (SuperEsfera s in esferas)
			if (_disputasDeSuper.Values.Any(d => d.Numero == s.Numero)) return s.Numero;
		return null;
	}

	/// <summary>O gesto de DAR na janela do Super Shenron de quem tem esferas suas (de 1 a 7), com os vizinhos na lista.</summary>
	private EntradaDoDragao EntradaDeDoar(ServerPlayer pl)
	{
		var e = new EntradaDoDragao
		{
			Id = AcoesDoDragao.Doar, Acao = true, Verbo = "sdb_doar",
			Nome = "Dar as suas Super Esferas",
			Desc = "Passa as Super Esferas que são suas a alguém AO SEU LADO, de vez: elas passam a ser dele(a), e não voltam. "
				 + "Ele(a) precisa aceitar.",
			Pergunta = "Dar as suas Super Esferas a quem?",
		};

		if (pl.Ficha.dead) { e.Pode = false; e.Motivo = "Um morto não dá esferas a ninguém."; return e; }
		if (EsferaEmDisputa(_supers.Where(s => string.Equals(s.Dono, pl.Assinatura, StringComparison.Ordinal))) is { } emDisputa)
		{
			e.Pode = false;
			e.Motivo = $"A Super Esfera {emDisputa} está sendo tomada: espere a disputa acabar.";
			return e;
		}

		foreach (ServerPlayer o in QuemPodeGuardarAsSete(pl).OrderByDescending(o => o.Id == pl.AlvoId)
															.ThenBy(o => o.NomeVisto, StringComparer.OrdinalIgnoreCase)
															.Take(FioDoMenuDoDragao.MaxEscolhas))
		{
			e.Escolhas.Add(new EscolhaDoDragao
			{
				Pedido = "#" + o.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
				Rotulo = o.NomeVisto,
				Marcado = o.Id == pl.AlvoId,
			});
		}

		if (e.Escolhas.Count == 0)
		{
			e.Pode = false;
			e.Motivo = "Chame para o seu lado quem vai receber: o gesto é presencial.";
		}
		return e;
	}

	/// <summary>A oferta de doacao de pe pra este jogador: as linhas de ACEITAR e de RECUSAR, como as da guarda.</summary>
	private void EntradasDaOfertaDeDoacao(ServerPlayer pl, MenuDoDragao m)
	{
		if (pl.Conta.Length == 0 || !_ofertasDeDoacao.TryGetValue(pl.Conta, out OfertaDeDoacao? oferta) || NowMs() > oferta.Ate) return;

		m.DePe = true;
		if (m.Segundos == 0)
			m.Segundos = (int)Math.Clamp((oferta.Ate - NowMs() + 999) / 1000, 0, ushort.MaxValue);
		m.Entradas.Add(new EntradaDoDragao
		{
			Id = AcoesDoDragao.AceitarDoacao, Acao = true, Verbo = "sdb_doacao_aceitar",
			Nome = $"Aceitar as Super Esferas de {oferta.DeNome}",
			Desc = $"{oferta.DeNome} te dá {oferta.Numeros.Length} Super Esfera(s), de vez: elas passam a ser suas.",
		});
		m.Entradas.Add(new EntradaDoDragao
		{
			Id = AcoesDoDragao.RecusarDoacao, Acao = true, Direto = true, Verbo = "sdb_doacao_recusar",
			Nome = "Recusar as Super Esferas",
			Desc = $"As esferas ficam com {oferta.DeNome}.",
		});
	}
}

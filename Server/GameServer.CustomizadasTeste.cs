using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Skills;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA DA CRIACAO DE TECNICAS (`--tecnicateste`) -- roda no BOOT, sem ninguem em jogo.
///
///     Godot --headless --path . --server --port 7961 --tecnicateste
///
/// ============================ O QUE ELA AFIRMA ============================
///  1. A TABELA DE PONTOS E A DO DM -- as dezoito compras, uma a uma, com o preco, o piso e o teto
///     de cada uma conferidos contra a linha do `customattacks.dm` de onde vieram.
///  2. OS DOIS TETOS DISPARAM. Nao "existem": disparam. As 10 tecnicas e os 5 pontos sao RECUSADOS
///     por chamada de producao, com motivo escrito.
///  2b. E O ORCAMENTO E UM INTERVALO FECHADO: `0 &lt;= Gasto &lt;= 5`. O piso em zero e decisao do
///     dono e nao porte (ver `TecnicaCustomizada.Gasto`) -- a desvantagem sem saldo e RECUSADA, e
///     nao aplicada de graca. O teto nao e afirmado por amostragem: a mesa e VARRIDA em largura,
///     todo estado alcancavel em ate seis cliques, nos tres tipos, e nenhuma sequencia chega a 6
///     pontos. Ver `VarrerTodasAsSequencias`.
///  3. A MESA EDITA UMA COPIA: descartar nao encosta na tecnica de pe (nem nos pontos dela).
///  4. ELAS ATRAVESSAM O DISCO, pelo `AccountStore` de verdade -- e save ANTIGO (campo nulo) entra
///     sem ramo de migracao.
///  5. AS TRES DISPARAM DE VERDADE, pelo mesmo `Disparar`/`Canalizar` das tecnicas portadas, com os
///     numeros que o jogador comprou chegando no projetil.
///  6. O VERBO `Custom_Attack&lt;n&gt;` chega, e um slot vazio e recusado DIZENDO por que.
///  7. A COR DO KI (`ca_cor`, o `Blast_Color()` do DM): escreve no `Appearance.CorKi`, recusa fora
///     da faixa e texto, respeita a porta do `Aura_and_Blast_Color` (carregando/voando/escudado),
///     `sortear` da outra cor, e a cor ATRAVESSA O DISCO sem ser re-derivada -- com o defeito
///     injetado da faixa desligada pra provar que a recusa sabe ficar vermelha.
///  8. A MESA ABRE POR PARTES (dono, 2026-10-12): cada tipo so depois da tecnica generica dele, nas
///     quatro portas (inventar, trocar o tipo, ajustar, confirmar). E, na familia 5, os outros dois
///     pedidos do mesmo dia: a carga do raio FICA NA MAO ate o segundo aperto (o "sai sozinho" e quem
///     o dispensa, sem zerar a carga) e o grito do disparo e o que o jogador escreveu.
///  9. (2026-12-18, o pedido 448) Quem gasta vigor pode vender folego. O Majin passou a gastar e o androide perpetuo
///     continua sem gastar. Uma tecnica de antes pode deixar de consumir vigor mesmo depois de o corpo ganhar o motor.
/// =========================================================================
///
/// ============================ CHAMA O CODIGO DE PRODUCAO ============================
/// Nao ha uma segunda tabela de precos, nao ha um `ComprarDeTeste` e nao ha um disparo paralelo.
/// As compras entram por <c>TecnicaCustomizada.Aplicar</c> (o mesmo metodo que o verbo
/// `ca_comprar` chama), as tecnicas nascem por <c>CriarTecnica</c>/<c>SalvarTecnica</c>, e os tiros
/// saem por <c>UsarTecnicaCustomizada</c> -- o mesmo que o `C2S.Habilidade` de um jogador aciona.
/// ==================================================================================
/// </summary>
public sealed partial class GameServer
{
	private int _tcOk, _tcFalhou;

	private void AfirmarTc(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _tcOk++; GD.Print($"[tecnica]   OK    {oque}"); return; }
		_tcFalhou++;
		GD.PrintErr($"[tecnica]   FALHA {oque}   {detalhe}");
	}

	/// <summary>
	/// AS TRES GENERICAS QUE ABREM A MESA (Bola de Ki, Onda de Ki, Esfera Teleguiada), dadas a um corpo de
	/// bancada pelos caminhos de PRODUCAO -- a skill comprada entra no livro, o degrau que concede o verb vira
	/// nivel.
	///
	/// POR QUE TODA BANCADA DA MESA CHAMA ISTO: elas medem pontos, arte, mira e disparo com corpos forjados
	/// crus, que nao sabem tecnica nenhuma. Desde que a mesa abre por partes, um corpo cru so mediria a recusa
	/// do portao -- que tem familia propria (a 8 desta bancada), com corpo cru e tudo.
	/// </summary>
	internal void AbrirAMesaDeBancada(ServerPlayer pl)
	{
		foreach (TipoDeProjetil t in TecnicaCustomizada.TiposDaMesa) DarAGenericaDeBancada(pl, t);
	}

	/// <summary>O mesmo, pro jogador LOGADO de um robo de cliente (que so tem o id). Verdadeiro = os tres tipos abriram.</summary>
	internal bool AbrirAMesaDeBancada(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		AbrirAMesaDeBancada(pl);
		return TecnicaCustomizada.TiposDaMesa.All(t => SabeTecnica(pl, TecnicaCustomizada.VerboQueAbre(t)));
	}

	/// <summary>
	/// A generica que abre UM tipo: a skill que a entrega na compra, senao o degrau que a concede.
	///
	/// O DEGRAU VAI COM A SKILL NO LIVRO, e nao so com o nivel: num jogador LOGADO o tique acerta os niveis com o
	/// livro (`NiveisDeSkill.Sincronizar`: *"skill esquecida sai"*), e o nivel de uma skill que o livro nao tem
	/// some no tique seguinte. Num corpo forjado ninguem sincroniza -- por isso a primeira versao deste palco
	/// passou na `--tecnicateste` e deixou o robo da `--kideponta` com a mesa fechada.
	/// </summary>
	private void DarAGenericaDeBancada(ServerPlayer pl, TipoDeProjetil t)
	{
		string verbo = TecnicaCustomizada.VerboQueAbre(t);
		if (_skills == null || SabeTecnica(pl, verbo)) return;

		if (_skills.Todas.FirstOrDefault(s => !s.Arvore && s.Verbos.Contains(verbo, StringComparer.OrdinalIgnoreCase)) is { } compra)
		{
			pl.Livro?.Dar(compra.Path);
			return;
		}
		foreach (Skill s in _skills.Todas)
		{
			if (s.Arvore || RegrasDeNivel.Get(s.Path) is not { } r) continue;
			foreach (Degrau d in r.Degraus)
			{
				if (d.Periodo != 0 || !d.Verbos.Contains(verbo, StringComparer.OrdinalIgnoreCase)) continue;
				pl.Livro?.Dar(s.Path);
				if (d.Nivel > pl.Niveis.Nivel(s.Path)) pl.Niveis.Por(s.Path, d.Nivel);
				return;
			}
		}
	}

	/// <summary>O <see cref="Forjar"/> das familias que USAM a mesa: o corpo ja sabe as tres genericas.</summary>
	private ServerPlayer ForjarInventor(string nome, Vec2 onde, double bp)
	{
		ServerPlayer pl = Forjar(nome, onde, bp);
		AbrirAMesaDeBancada(pl);
		return pl;
	}

	public void RodarBancadaDeTecnicas()
	{
		_tcOk = _tcFalhou = 0;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);   // a familia 5 precisa de chao livre
		GD.Print("[tecnica] ================ A CRIACAO DE TECNICAS DE KI ================");

		try
		{
			ATabelaDePontos();
			OsTetosDisparam();
			AMesaEditaUmaCopia();
			ElasAtravessamODisco();
			AsTresDisparam();
			ODespachoDoVerbo();
			ACorDoKi();
			AMesaAbrePorPartes();
			QuemNuncaCansaNaoVendeFolego();
		}
		finally
		{
			EscutaDeAvisos = null;
			LimparTudoDaBancada();
		}

		GD.Print($"[tecnica] ================ {_tcOk} passaram, {_tcFalhou} falharam ================");
	}

	/// <summary>
	/// 7) A COR DO KI -- ver <c>GameServer.CorDoKi</c>. Chama o verbo de producao com o texto que
	/// chegaria do fio, e le o que o servidor guardou (e o que o disco devolve).
	/// </summary>
	private void ACorDoKi()
	{
		GD.Print("[tecnica] -- 7) A COR DO KI (`ca_cor`: o `Blast_Color` do DM, a porta do `Aura_and_Blast_Color` e o disco)");
		ServerPlayer pl = Forjar("Pintor", CorredorLivre(5), bp: 5_000);
		EscutaDeAvisos = [];

		CorDoKi(pl, "200,40,40");
		AfirmarTc("`ca_cor 200,40,40` escreve a cor no `Appearance.CorKi` e avisa o dono",
				  pl.Visual.CorKi is { R: 200, G: 40, B: 40 } && EscutaDeAvisos.Exists(a => a.Contains("200, 40, 40")),
				  $"{pl.Visual.CorKi?.R},{pl.Visual.CorKi?.G},{pl.Visual.CorKi?.B} | {string.Join(" | ", EscutaDeAvisos)}");

		EscutaDeAvisos.Clear();
		CorDoKi(pl, "999,0,0");
		AfirmarTc("999,0,0 e RECUSADO (cada canal e 0..255), com motivo, e a cor fica como estava",
				  pl.Visual.CorKi is { R: 200, G: 40, B: 40 } && EscutaDeAvisos.Exists(a => a.Contains("cor invalida")),
				  string.Join(" | ", EscutaDeAvisos));
		CorDoKi(pl, "azul");
		CorDoKi(pl, "1,2");
		CorDoKi(pl, "-1,0,0");
		AfirmarTc("texto, dois canais e canal negativo tambem sao recusados", pl.Visual.CorKi is { R: 200, G: 40, B: 40 });

		// A PORTA (`Settings.dm:292`): carregando, escudado ou voando a cor nao muda.
		EscutaDeAvisos.Clear();
		pl.Carregando = true;
		CorDoKi(pl, "1,2,3");
		AfirmarTc("carregando Ki a cor NAO muda, e o dono ouve que precisa parar (`if(!powerup&&!shielding&&!flight)`)",
				  pl.Visual.CorKi is { R: 200, G: 40, B: 40 } && EscutaDeAvisos.Exists(a => a.Contains("parar")),
				  string.Join(" | ", EscutaDeAvisos));
		pl.Carregando = false;
		pl.Voando = true;
		CorDoKi(pl, "1,2,3");
		AfirmarTc("voando, idem", pl.Visual.CorKi is { R: 200, G: 40, B: 40 });
		pl.Voando = false;
		CorDoKi(pl, "1,2,3");
		AfirmarTc("(controle) parado no chao, a mesma chamada passa", pl.Visual.CorKi is { R: 1, G: 2, B: 3 });

		// SORTEAR: o rand(0,255) da criacao. Duas vezes seguidas dando a mesma cor e 1 em 16 milhoes.
		CorDoKi(pl, "sortear");
		Jandirus.Core.Appearance.Rgb? primeira = pl.Visual.CorKi;
		CorDoKi(pl, "sortear");
		AfirmarTc("`sortear` da uma cor, e outra a cada chamada",
				  primeira != null && pl.Visual.CorKi is { } s2 && !(s2.R == primeira.Value.R && s2.G == primeira.Value.G && s2.B == primeira.Value.B));

		// O DISCO: a cor escolhida volta LETRA POR LETRA, e o `ParaJogador` nao a re-deriva do nome.
		CorDoKi(pl, "10,20,30");
		string pasta = Path.Combine(Path.GetTempPath(), "jandirus_corki_" + Guid.NewGuid().ToString("N"));
		try
		{
			var loja = new AccountStore(pasta);
			var conta = new AccountSave { Conta = "bancada_corki" };
			conta.Slots[0] = AccountStore.DeJogador(pl, 0);
			loja.Gravar(conta);
			CharacterSave? volta = loja.Carregar("bancada_corki")?.Slots[0];
			AfirmarTc("a cor do ki atravessa o disco (10,20,30 -> 10,20,30)",
					  volta?.Visual?.CorKi is { R: 10, G: 20, B: 30 });

			var renascido = new ServerPlayer { Id = 7, Ficha = pl.Ficha };
			if (volta != null) AccountStore.ParaJogador(volta, renascido);
			AfirmarTc("...e o `ParaJogador` a mantem em vez de re-derivar do nome (o `??=` so vale pra quem nunca escolheu)",
					  renascido.Visual.CorKi is { R: 10, G: 20, B: 30 },
					  $"{renascido.Visual.CorKi?.R},{renascido.Visual.CorKi?.G},{renascido.Visual.CorKi?.B}");
		}
		catch (Exception e)
		{
			AfirmarTc("a cor do ki atravessa o disco", false, e.Message);
		}
		finally
		{
			try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
			catch (Exception e) { GD.Print($"[tecnica] nao consegui apagar {pasta}: {e.Message}"); }
		}

		// O DEFEITO INJETADO: com a faixa desligada, 999,0,0 PASSA (grampeado em 255) -- ou seja a
		// afirmacao "999 e recusado" la em cima sabe ficar vermelha.
		AceitarQualquerCorDeTeste = true;
		try
		{
			CorDoKi(pl, "999,0,0");
			AfirmarTc("(injetado) com a faixa desligada, 999,0,0 passa como 255,0,0 -- a recusa de cima e uma guarda de verdade",
					  pl.Visual.CorKi is { R: 255, G: 0, B: 0 });
		}
		finally { AceitarQualquerCorDeTeste = false; }

		EscutaDeAvisos = null;
		LimparTudoDaBancada();
	}

	/// <summary>Uma tecnica nova, no padrao do DM, do tipo pedido.</summary>
	private static TecnicaCustomizada Nova(TipoDeProjetil tipo = TipoDeProjetil.Beam)
	{
		var t = new TecnicaCustomizada { Id = 1 };
		t.PorTipo(tipo);
		return t;
	}

	/// <summary>Aplica e devolve se passou. O `porque` fica no <paramref name="motivo"/>.</summary>
	private static bool Comprar(TecnicaCustomizada t, Compra c, double arg, out string motivo)
		=> t.Aplicar(c, arg, out motivo);

	private static bool Comprar(TecnicaCustomizada t, Compra c) => t.Aplicar(c, 0, out _);

	// =====================================================================
	// 1) A TABELA DE PONTOS, LINHA A LINHA CONTRA O DM
	// =====================================================================
	/// <summary>
	/// AS DEZOITO COMPRAS. Cada afirmacao cita a linha do `customattacks.dm` de onde o numero saiu.
	///
	/// ============================ POR QUE ELA E TAO LONGA ============================
	/// Porque no original ela E longa: dezoito `verb`, cada um com a sua propria copia da guarda
	/// `if (spent + N <= total)`. Testar "algumas" seria testar as que eu ja sabia que estavam
	/// certas -- e as tres que divergiam do resto (estamina, carga e o ramo fino da velocidade) sao
	/// exatamente as que nao chamariam atencao.
	/// ============================================================================
	/// </summary>
	private void ATabelaDePontos()
	{
		GD.Print("[tecnica] -- 1) A TABELA DE PONTOS E A DO `customattacks.dm`");

		// ---------------------------------------------------------------- os padroes (`:77-92`)
		TecnicaCustomizada p = Nova();
		AfirmarTc("os padroes sao os do DM (dano 0,8 / carga 1 / Ki 20 / velocidade 1 / alcance 20)",
				  Math.Abs(p.BaseDano - 0.8) < 1e-9 && Math.Abs(p.CargaMinima - 1) < 1e-9
				  && Math.Abs(p.CustoKi - 20) < 1e-9 && Math.Abs(p.Velocidade - 1) < 1e-9
				  && Math.Abs(p.Alcance - 20) < 1e-9 && Math.Abs(p.DistanciaMod - 1) < 1e-9,
				  $"{p.BaseDano}/{p.CargaMinima}/{p.CustoKi}/{p.Velocidade}/{p.Alcance}");
		AfirmarTc("o orcamento e 5 (`total_custompoints`, `:87`) e comeca inteiro",
				  TecnicaCustomizada.PontosTotais == 5 && p.Gasto == 0 && p.Restantes == 5);

		// ---------------------------------------------------------------- dano: +-0,1 por ponto
		TecnicaCustomizada t = Nova();
		Comprar(t, Compra.DanoMais);
		AfirmarTc("dano +0,1 custa 1 ponto (`:962`)",
				  Math.Abs(t.BaseDano - 0.9) < 1e-9 && t.Gasto == 1, $"{t.BaseDano} / gasto {t.Gasto}");

		// ============================ TODO ESTORNO COMECA COM SALDO NA MAO ============================
		// Daqui pra baixo, toda medida de compra que RENDE ponto abre gastando primeiro. Nao e enfeite
		// de teste: com o piso em zero do dono (`TecnicaCustomizada.Gasto`), medir um estorno num
		// rascunho zerado mediria a RECUSA e nao o preco -- e a linha ficaria verde por acidente se
		// alguem trocasse o preco depois.
		// =========================================================================================
		t = Nova();
		Comprar(t, Compra.DanoMais);        // gasto 1, dano 0,9
		Comprar(t, Compra.DanoMenos);
		AfirmarTc("dano -0,1 DEVOLVE 1 ponto (`:973`)",
				  Math.Abs(t.BaseDano - 0.8) < 1e-9 && t.Gasto == 0, $"{t.BaseDano} / gasto {t.Gasto}");

		// O PISO DO CAMPO E O PISO DO SALDO SAO DOIS PISOS DIFERENTES, e este bloco separa os dois.
		// Com os 5 pontos gastos em outra coisa, cabem CINCO estornos de potencia (o saldo acaba antes
		// do campo); com o dano rebaixado ate 0,1, e o campo que acaba antes.
		t = Nova();
		// CINCO PONTOS LONGE DA POTENCIA: 4 degraus de velocidade (1 -> 5, o teto) e 1 de carga curta.
		for (int i = 0; i < 4; i++) Comprar(t, Compra.VelocidadeMais);
		Comprar(t, Compra.CargaMenos);
		AfirmarTc("cinco pontos gastos fora da potencia (4 de velocidade + 1 de carga)",
				  t.Gasto == 5, $"gasto {t.Gasto} / velocidade {t.Velocidade} / carga {t.CargaMinima}");
		int estornos = 0;
		while (Comprar(t, Compra.DanoMenos)) estornos++;
		AfirmarTc("o SALDO acaba antes do campo: 5 gastos = 5 estornos de potencia, e para no zero",
				  estornos == 5 && t.Gasto == 0 && Math.Abs(t.BaseDano - 0.3) < 1e-9,
				  $"{estornos} estornos / dano {t.BaseDano} / gasto {t.Gasto}");
		AfirmarTc("...e o sexto recusa DIZENDO por que (o clique nao enfraquece a tecnica de graca)",
				  !Comprar(t, Compra.DanoMenos, 0, out string pq) && pq.Length > 0
				  && Math.Abs(t.BaseDano - 0.3) < 1e-9, pq);

		// AGORA O PISO DO CAMPO. 7 degraus de 0,8 ate 0,1, e o saldo tem que dar conta dos 7 -- so que
		// o orcamento so vai a 5, entao ninguem chega no piso de 0,1 sem antes acabar o dinheiro. E
		// exatamente o que o dono cortou: no DM esse caminho rendia os 7 e abria 12 pontos.
		t = Nova();
		for (int i = 0; i < 4; i++) Comprar(t, Compra.VelocidadeMais);
		Comprar(t, Compra.CargaMenos);
		while (Comprar(t, Compra.DanoMenos)) { }
		AfirmarTc("o piso de dano de 0,1 (`:972`) ficou INALCANCAVEL: o orcamento de 5 acaba em 0,3",
				  Math.Abs(t.BaseDano - 0.3) < 1e-9 && t.Gasto == 0, $"{t.BaseDano} / gasto {t.Gasto}");
		AfirmarTc("...e o orcamento voltou inteiro, e nao engordado (o piso do dono)",
				  t.Restantes == TecnicaCustomizada.PontosTotais, $"restam {t.Restantes}");

		// ---------------------------------------------------------------- carga: +-0,4 s, piso 0,2
		t = Nova();
		Comprar(t, Compra.DanoMais);        // gasto 1
		Comprar(t, Compra.CargaMais);
		AfirmarTc("carga +0,4 s DEVOLVE 1 ponto (`:940`)",
				  Math.Abs(t.CargaMinima - 1.4) < 1e-9 && t.Gasto == 0, $"{t.CargaMinima}");

		t = Nova();
		Comprar(t, Compra.CargaMenos);
		Comprar(t, Compra.CargaMenos);
		AfirmarTc("carga -0,4 s custa 1 ponto, e de 1 s so cabem DOIS passos (`:948`)",
				  Math.Abs(t.CargaMinima - 0.2) < 1e-9 && t.Gasto == 2, $"{t.CargaMinima}");
		AfirmarTc("...o piso de carga e 0,2 s (`:947`)", !Comprar(t, Compra.CargaMenos, 0, out pq), pq);

		// ---------------------------------------------------------------- Ki: +-40, piso 20
		t = Nova();
		Comprar(t, Compra.DanoMais);        // gasto 1
		Comprar(t, Compra.KiMais);
		AfirmarTc("Ki +40 DEVOLVE 1 ponto (`:983`)",
				  Math.Abs(t.CustoKi - 60) < 1e-9 && t.Gasto == 0, $"{t.CustoKi}");
		Comprar(t, Compra.KiMenos);
		AfirmarTc("Ki -40 custa 1 ponto e volta ao padrao (`:991`)",
				  Math.Abs(t.CustoKi - 20) < 1e-9 && t.Gasto == 1, $"{t.CustoKi}");
		AfirmarTc("...e no padrao de 20 nao da pra baratear: o piso E o padrao (`:990`)",
				  !Comprar(t, Compra.KiMenos, 0, out pq), pq);

		// ---------------------------------------------------------------- estamina: ELA DEVOLVE 2
		// E OS 2 PRECISAM EXISTIR. Este e o unico estorno de DOIS pontos da tabela, entao e o unico
		// que um unico ponto gasto nao paga -- e por isso ele abre com quatro.
		t = Nova();
		for (int i = 0; i < 4; i++) Comprar(t, Compra.DanoMais);   // gasto 4

		TecnicaCustomizada pobre = Nova();
		Comprar(pobre, Compra.DanoMais);   // gasto 1 -- um a menos do que o folego devolve
		AfirmarTc("com 1 ponto gasto, ligar o folego (que devolve 2) e RECUSADO com motivo",
				  !Comprar(pobre, Compra.StaminaLigar, 0, out pq) && pq.Length > 0
				  && !pobre.UsaStamina, pq);

		Comprar(t, Compra.StaminaLigar);
		AfirmarTc("ligar o folego DEVOLVE 2 pontos e crava o custo em 1 (`:1008`)",
				  t.UsaStamina && Math.Abs(t.CustoStamina - 1) < 1e-9 && t.Gasto == 2,
				  $"gasto {t.Gasto} / custo {t.CustoStamina}");
		Comprar(t, Compra.StaminaMais);
		Comprar(t, Compra.StaminaMais);
		AfirmarTc("cada ponto de folego a mais DEVOLVE 1 (`:1025`)",
				  Math.Abs(t.CustoStamina - 3) < 1e-9 && t.Gasto == 0, $"{t.CustoStamina} / {t.Gasto}");
		Comprar(t, Compra.StaminaDesligar);
		AfirmarTc("desligar cobra o folego de volta MAIS os 2 (`:1013`): 0 + 4 = 4",
				  !t.UsaStamina && t.CustoStamina == 0 && t.Gasto == 4, $"gasto {t.Gasto}");

		t = Nova();
		for (int i = 0; i < 2; i++) Comprar(t, Compra.DanoMais);
		Comprar(t, Compra.StaminaLigar);
		AfirmarTc("o piso do folego e 1 (`:1031`)", !Comprar(t, Compra.StaminaMenos, 0, out pq), pq);

		// ---------------------------------------------------------------- velocidade: dois passos
		t = Nova();
		for (int i = 0; i < 4; i++) Comprar(t, Compra.VelocidadeMais);
		AfirmarTc("velocidade sobe de 1 em 1 ate 5, 1 ponto cada (`:1047`)",
				  Math.Abs(t.Velocidade - 5) < 1e-9 && t.Gasto == 4, $"{t.Velocidade} / {t.Gasto}");
		AfirmarTc("...e 5 e o teto (`:1046`)", !Comprar(t, Compra.VelocidadeMais, 0, out pq), pq);

		t = Nova();
		for (int i = 0; i < 4; i++) Comprar(t, Compra.DanoMais);   // gasto 4, pra financiar os 4 degraus
		for (int i = 0; i < 4; i++) Comprar(t, Compra.VelocidadeMenos);
		AfirmarTc("abaixo de 1 o passo e 0,2 e cada degrau DEVOLVE 1 (`:1065`)",
				  Math.Abs(t.Velocidade - 0.2) < 1e-9 && t.Gasto == 0, $"{t.Velocidade} / {t.Gasto}");
		AfirmarTc("...e o piso e 0,2 (`:1064`), que aqui chega antes do piso do saldo",
				  !Comprar(t, Compra.VelocidadeMenos, 0, out pq), pq);

		// ---------------------------------------------------------------- instantaneo: 2 pontos
		t = Nova();
		Comprar(t, Compra.InstantaneoLigar);
		AfirmarTc("ataque instantaneo custa 2 pontos (`:1321`)",
				  t.Instantaneo && t.Gasto == 2, $"gasto {t.Gasto}");
		Comprar(t, Compra.InstantaneoDesligar);
		AfirmarTc("...e tira-lo devolve os mesmos 2 (`:1334`)", !t.Instantaneo && t.Gasto == 0);

		AfirmarTc("instantaneo e MODIFICADOR DE RAIO: a bola recusa (`:1306`)",
				  !Comprar(Nova(TipoDeProjetil.Blast), Compra.InstantaneoLigar, 0, out pq), pq);

		// ---------------------------------------------------------------- alcance: 1 ponto por tile
		t = Nova();
		Comprar(t, Compra.Alcance, 25, out _);
		AfirmarTc("alcance +5 tiles custa 5 pontos, 1 por tile (`:1346`)",
				  Math.Abs(t.Alcance - 25) < 1e-9 && t.Gasto == 5, $"{t.Alcance} / {t.Gasto}");

		// -5 TILES DEVOLVE 5, E OS 5 PRECISAM TER SIDO GASTOS. E o maior estorno de um clique so da
		// tabela, entao e ele que mostra o piso agindo sobre um numero grande e nao sobre o 1.
		t = Nova();
		AfirmarTc("encurtar o alcance sem nada gasto e RECUSADO (o estorno de 5 nao tem de onde sair)",
				  !Comprar(t, Compra.Alcance, 15, out pq)
				  && Math.Abs(t.Alcance - TecnicaCustomizada.AlcancePadrao) < 1e-9, pq);
		for (int i = 0; i < 5; i++) Comprar(t, Compra.DanoMais);
		Comprar(t, Compra.Alcance, 15, out _);
		AfirmarTc("...e com os 5 gastos ele DEVOLVE os 5", Math.Abs(t.Alcance - 15) < 1e-9 && t.Gasto == 0,
				  $"{t.Alcance} / {t.Gasto}");
		AfirmarTc("o alcance minimo e 5 tiles (`:1347`)",
				  !Comprar(Nova(), Compra.Alcance, 4, out pq), pq);
		AfirmarTc("alcance tambem e so de raio", !Comprar(Nova(TipoDeProjetil.Guided), Compra.Alcance, 25, out pq), pq);

		// ---------------------------------------------------------------- modificador de distancia
		t = Nova();
		Comprar(t, Compra.DistanciaMod, 1.5, out _);
		AfirmarTc("o modificador de distancia custa 1 ponto a cada 0,1 -- `round((x-rm)*10)` (`:1377`)",
				  Math.Abs(t.DistanciaMod - 1.5) < 1e-9 && t.Gasto == 5, $"{t.DistanciaMod} / {t.Gasto}");
		AfirmarTc("...e por isso 1,6 NAO cabe nos 5 pontos (o texto do DM que dizia \"2 points\" mentia)",
				  !Comprar(Nova(), Compra.DistanciaMod, 1.6, out pq), pq);
		AfirmarTc("o minimo do modificador e 0,5 (`:1378`)",
				  !Comprar(Nova(), Compra.DistanciaMod, 0.4, out pq), pq);

		// ---------------------------------------------------------------- carregavel
		t = Nova();
		Comprar(t, Compra.DanoMais);
		Comprar(t, Compra.DanoMais);    // gasto 2, pra pagar os dois degraus de carga
		Comprar(t, Compra.CargaMais);
		Comprar(t, Compra.CargaMais);   // carga 1,8 s, gasto 0
		Comprar(t, Compra.CarregavelDesligar);
		AfirmarTc("desligar a carga cobra `(carga-1)*2,5 + 1` (`:922`, `:929`): 2 + 1 = 3",
				  !t.Carregavel && Math.Abs(t.CargaMinima - 1) < 1e-9 && t.Gasto == 3,
				  $"carga {t.CargaMinima} / gasto {t.Gasto}");
		AfirmarTc("...e o 2,5 magico do DM E o inverso do passo de 0,4 s",
				  Math.Abs(TecnicaCustomizada.PontosPorSegundoDeCarga - 2.5) < 1e-9);

		// ---------------------------------------------------------------- o tipo manda na carga
		AfirmarTc("o raio nasce carregando e a bola nao (`PickAttackType`, `:874`/`:885`)",
				  Nova().Carregavel && !Nova(TipoDeProjetil.Blast).Carregavel
				  && !Nova(TipoDeProjetil.Guided).Carregavel);
	}

	// =====================================================================
	// 2) OS TETOS
	// =====================================================================
	/// <summary>
	/// OS DOIS TETOS, E ELES DISPARAM.
	///
	/// A regra 0.7 da casa em pessoa: *"um teto que nunca e atingido e indistinguivel de teto
	/// nenhum"*. Aqui os dois sao levados ate a borda por chamada de producao, e a recusa e LIDA --
	/// nao basta o estado nao mudar, o jogador tem que ouvir por que.
	/// </summary>
	private void OsTetosDisparam()
	{
		GD.Print("[tecnica] -- 2) OS DOIS TETOS DISPARAM (10 tecnicas, 5 pontos)");

		// ---------------------------------------------------------------- o teto de pontos
		TecnicaCustomizada t = Nova();
		for (int i = 0; i < 5; i++) Comprar(t, Compra.DanoMais);
		AfirmarTc("os 5 pontos gastam-se inteiros", t.Gasto == 5 && t.Restantes == 0);
		AfirmarTc("...e o SEXTO e recusado com motivo",
				  !Comprar(t, Compra.DanoMais, 0, out string pq) && pq.Length > 0, pq);
		AfirmarTc("...e a recusa nao mexeu em nada", Math.Abs(t.BaseDano - 1.3) < 1e-9 && t.Gasto == 5,
				  $"{t.BaseDano} / {t.Gasto}");

		// UMA COMPRA DE 2 COM 1 PONTO NA MAO: a guarda tem que olhar o CUSTO e nao "sobrou alguma
		// coisa?". Foi este `if` que o DM escreveu diferente em tres lugares.
		t = Nova();
		for (int i = 0; i < 4; i++) Comprar(t, Compra.DanoMais);
		AfirmarTc("com 1 ponto na mao, uma compra de 2 e recusada (o instantaneo)",
				  t.Restantes == 1 && !Comprar(t, Compra.InstantaneoLigar, 0, out pq), pq);

		// ---------------------------------------------------------------- o piso, pelo outro lado
		// O PISO EM ZERO DO DONO, NA BORDA. Uma desvantagem com o orcamento inteiro na mao nao rende
		// nada -- e a decisao foi RECUSAR o clique, e nao aplica-lo de graca. Entao o campo tem que
		// ficar PARADO junto com o saldo: se a potencia caisse pra 0,7 e o gasto ficasse em 0, o
		// jogador teria pago a desvantagem e recebido nada.
		t = Nova();
		AfirmarTc("com 0 gasto, a desvantagem e recusada COM MOTIVO e a tecnica nao muda",
				  !Comprar(t, Compra.DanoMenos, 0, out pq) && pq.Length > 0
				  && Math.Abs(t.BaseDano - TecnicaCustomizada.DanoPadrao) < 1e-9 && t.Gasto == 0,
				  $"{pq} | dano {t.BaseDano} gasto {t.Gasto}");

		// ---------------------------------------------------------------- a invariante, VARRIDA
		VarrerTodasAsSequencias();

		// ---------------------------------------------------------------- o teto de dez tecnicas
		ServerPlayer pl = ForjarInventor("Inventor", CorredorLivre(4), bp: 5_000);
		EscutaDeAvisos = [];
		for (int i = 0; i < TecnicaCustomizada.Maximo; i++)
		{
			CriarTecnica(pl);
			if (pl.Mesa != null) pl.Mesa.Nome = $"Tecnica {i + 1}";
			SalvarTecnica(pl);
		}
		AfirmarTc($"{TecnicaCustomizada.Maximo} tecnicas cabem, com ids 1..{TecnicaCustomizada.Maximo}",
				  pl.Customizadas.Count == TecnicaCustomizada.Maximo
				  && pl.Customizadas[0].Id == 1
				  && pl.Customizadas[^1].Id == TecnicaCustomizada.Maximo,
				  $"{pl.Customizadas.Count}");

		EscutaDeAvisos.Clear();
		CriarTecnica(pl);
		AfirmarTc("...a DECIMA PRIMEIRA e recusada, e a mesa nem abre",
				  pl.Mesa == null && pl.Customizadas.Count == TecnicaCustomizada.Maximo);
		AfirmarTc("...e o jogador OUVE por que (o `switch` sem `else` do DM saia calado)",
				  EscutaDeAvisos.Exists(a => a.Contains("cabem", StringComparison.OrdinalIgnoreCase)),
				  string.Join(" | ", EscutaDeAvisos));

		// ESQUECER ABRE O SLAO CERTO. `Count+1` reusaria um id ocupado -- ver `CriarTecnica`.
		EsquecerTecnica(pl, "4");
		CriarTecnica(pl);
		AfirmarTc("esquecer a 4 libera o ID 4, e nao o 11",
				  pl.Mesa?.Id == 4, $"id {pl.Mesa?.Id}");
		CancelarMesa(pl);

		EscutaDeAvisos = null;
		LimparTudoDaBancada();
	}

	/// <summary>
	/// ============================ NAO EXISTE SEQUENCIA DE CLIQUES QUE GASTE MAIS DE 5 ============================
	/// Esta e a afirmacao que faltava, e ela e a razao inteira do orcamento existir. As de cima
	/// provam que ESTE clique e recusado; esta prova que NENHUMA combinacao de cliques chega la --
	/// que e coisa diferente, porque o furo de orcamento nunca mora num botao, mora no caminho.
	/// Foi assim no proprio DM: o ramo fino da velocidade (divergencia 2 de 3) so estourava o teto
	/// pra quem tivesse DESCIDO a velocidade abaixo de 1 antes. Um clique isolado nunca acharia.
	///
	/// E VARREDURA, E NAO AMOSTRA. O que estava aqui antes eram 4000 cliques a esmo com semente
	/// fixa: aquilo passa por muita coisa, mas so responde "nao achei", e uma semente diferente
	/// responderia outra coisa. Aqui a mesa e explorada em LARGURA -- todo estado alcancavel, todo
	/// botao a partir dele -- com um conjunto de estados ja vistos pra nao repetir caminho. Quando a
	/// fila esvazia, a resposta e "nao existe", e nao "nao achei".
	///
	/// O TETO DE PROFUNDIDADE E DE ESTADOS existe porque a mesa e INFINITA: `DanoMais` e `CargaMais`
	/// nao tem teto de campo nenhum, entao da pra gastar 5 na potencia, recuperar 5 alongando a
	/// carga, gastar 5 na potencia de novo, pra sempre -- cada volta num estado novo. O corte e
	/// honesto e esta escrito: varre-se tudo ate `Passos` cliques.
	///
	/// COMO ELA REPROVA: tire o `if (novo > PontosTotais)` do `Cobrar` e ela acha o caminho em
	/// milissegundos e IMPRIME a sequencia de botoes que estourou -- que e o que se quer ler as
	/// 3h da manha, e nao "a invariante falhou".
	/// ======================================================================================================
	/// </summary>
	private void VarrerTodasAsSequencias()
	{
		const int Passos = 6;
		const int TetoDeEstados = 250_000;

		// OS ARGUMENTOS DOS DOIS BOTOES QUE PEDEM NUMERO. Escolhidos nas BORDAS e nao a esmo: os dois
		// pisos, os dois padroes, um passo pra cada lado deles, e um valor bem longe -- que e onde um
		// preco calculado (`quer - Alcance`, `(quer - mod) * 10`) erra, se for errar.
		double[] alcances = [4, 5, 6, 19, 20, 21, 25, 60];
		double[] mods = [0.4, 0.5, 0.6, 0.9, 1.0, 1.1, 1.5, 2.0];

		// Cada "clique" e um botao mais o argumento dele. E esta lista que representa o painel.
		List<(Compra C, double Arg)> cliques = [];
		foreach (Compra c in Enum.GetValues<Compra>())
		{
			if (c == Compra.Alcance) foreach (double a in alcances) cliques.Add((c, a));
			else if (c == Compra.DistanciaMod) foreach (double a in mods) cliques.Add((c, a));
			else cliques.Add((c, 0));
		}

		// A CHAVE DO ESTADO. Tem que ser TUDO que uma compra pode mexer -- um campo de fora deixaria
		// dois estados diferentes parecerem iguais e a varredura pularia o caminho que importa.
		static string Chave(TecnicaCustomizada t) =>
			$"{t.Tipo}|{t.BaseDano:0.####}|{t.CargaMinima:0.####}|{t.CustoKi:0.####}|{t.CustoStamina:0.####}"
			+ $"|{(t.UsaStamina ? 1 : 0)}{(t.Carregavel ? 1 : 0)}{(t.Instantaneo ? 1 : 0)}{(t.Teleguiado ? 1 : 0)}"
			+ $"|{t.Velocidade:0.####}|{t.Alcance:0.####}|{t.DistanciaMod:0.####}|{t.Gasto}";

		int estourou = 0, afundou = 0, vistos = 0, maiorGasto = 0, cortouPorTeto = 0;
		bool viuOTeto = false, viuORecusar = false;
		string caminhoRuim = "";

		// OS TRES TIPOS SAO TRES PAINEIS DIFERENTES: os modificadores de raio so existem no Beam, e o
		// `Carregavel` nasce diferente em cada um. Varrer so o raio deixaria a bola sem varredura.
		foreach (TipoDeProjetil tipo in Enum.GetValues<TipoDeProjetil>())
		{
			if (tipo is not (TipoDeProjetil.Beam or TipoDeProjetil.Blast or TipoDeProjetil.Guided)) continue;

			var jaVi = new HashSet<string>();
			var fila = new Queue<(TecnicaCustomizada T, int Passo, string Caminho)>();
			TecnicaCustomizada raiz = Nova(tipo);
			jaVi.Add(Chave(raiz));
			fila.Enqueue((raiz, 0, ""));

			while (fila.Count > 0)
			{
				(TecnicaCustomizada atual, int passo, string caminho) = fila.Dequeue();
				if (passo >= Passos) continue;

				foreach ((Compra c, double arg) in cliques)
				{
					TecnicaCustomizada filho = atual.Clonar();
					bool passou = filho.Aplicar(c, arg, out _);
					if (!passou) { viuORecusar = true; continue; }

					string trilha = caminho.Length == 0 ? $"{c}({arg:0.#})" : $"{caminho} -> {c}({arg:0.#})";

					// AS DUAS BORDAS, MEDIDAS NO ESTADO E NAO NA CHAMADA. Guardar a trilha inteira e o
					// que transforma "falhou" em "clique isto, nesta ordem".
					if (filho.Gasto > TecnicaCustomizada.PontosTotais)
					{ estourou++; if (caminhoRuim.Length == 0) caminhoRuim = trilha; }
					if (filho.Gasto < 0)
					{ afundou++; if (caminhoRuim.Length == 0) caminhoRuim = trilha; }

					if (filho.Gasto > maiorGasto) maiorGasto = filho.Gasto;
					if (filho.Gasto == TecnicaCustomizada.PontosTotais) viuOTeto = true;

					if (!jaVi.Add(Chave(filho))) continue;
					vistos++;
					if (jaVi.Count >= TetoDeEstados) { cortouPorTeto++; fila.Clear(); break; }
					fila.Enqueue((filho, passo + 1, trilha));
				}
			}
		}

		AfirmarTc($"VARREDURA: {vistos} mesas alcancaveis em ate {Passos} cliques, e NENHUMA passa dos "
				  + $"{TecnicaCustomizada.PontosTotais} pontos",
				  estourou == 0, $"{estourou} estados furaram o teto, o primeiro por: {caminhoRuim}");
		AfirmarTc("...e nenhuma delas afunda abaixo do piso de zero (o corte do dono, pelo mesmo funil)",
				  afundou == 0, $"{afundou} estados furaram o piso, o primeiro por: {caminhoRuim}");

		// ---- A VARREDURA NAO PODE SER VAZIA ----
		// Uma busca que nao anda tambem devolve "nenhum furo". Estas tres linhas sao o que separa
		// "varri e nao existe" de "nao varri". A regra 0.7 de novo: um teto que nunca e atingido e
		// indistinguivel de teto nenhum -- entao a varredura tem que PROVAR que encostou nele.
		AfirmarTc("...e a varredura andou de verdade (milhares de mesas, e nao um punhado)",
				  vistos > 5_000 && cortouPorTeto == 0,
				  $"{vistos} mesas, cortou por teto de estados {cortouPorTeto} vez(es)");
		AfirmarTc("...e ela ENCOSTOU no teto: houve mesa com os 5 pontos gastos",
				  viuOTeto && maiorGasto == TecnicaCustomizada.PontosTotais, $"maior gasto visto {maiorGasto}");
		AfirmarTc("...e houve recusa pelo caminho (se nada fosse recusado, nao haveria guarda testada)",
				  viuORecusar);
	}

	// =====================================================================
	// 3) A MESA EDITA UMA COPIA
	// =====================================================================
	private void AMesaEditaUmaCopia()
	{
		GD.Print("[tecnica] -- 3) A MESA EDITA UMA COPIA (descartar nao encosta na tecnica de pe)");

		ServerPlayer pl = ForjarInventor("Copista", CorredorLivre(4), bp: 5_000);
		CriarTecnica(pl);
		pl.Mesa!.Nome = "Original";
		ComprarNaMesa(pl, nameof(Compra.DanoMais));
		SalvarTecnica(pl);

		TecnicaCustomizada firme = pl.Customizadas[0];
		double danoAntes = firme.BaseDano;
		int gastoAntes = firme.Gasto;

		EditarTecnica(pl, "1");
		AfirmarTc("abrir pra ajustar cria uma COPIA, e nao a propria",
				  pl.Mesa != null && !ReferenceEquals(pl.Mesa, firme));

		ComprarNaMesa(pl, nameof(Compra.DanoMais));
		ComprarNaMesa(pl, nameof(Compra.DanoMais));
		TextoDaMesa(pl, "nome/Estragada");
		AfirmarTc("...mexer na copia NAO mexe na tecnica de pe",
				  Math.Abs(firme.BaseDano - danoAntes) < 1e-9 && firme.Gasto == gastoAntes
				  && firme.Nome == "Original",
				  $"{firme.Nome} {firme.BaseDano} / {firme.Gasto}");

		CancelarMesa(pl);
		AfirmarTc("...e descartar joga a copia fora inteira (nome, numeros e PONTOS)",
				  pl.Mesa == null && pl.Customizadas[0].Nome == "Original"
				  && Math.Abs(pl.Customizadas[0].BaseDano - danoAntes) < 1e-9
				  && pl.Customizadas[0].Gasto == gastoAntes);

		// CONFIRMAR, AI SIM, ESCREVE.
		EditarTecnica(pl, "1");
		ComprarNaMesa(pl, nameof(Compra.DanoMais));
		TextoDaMesa(pl, "nome/Ajustada");
		SalvarTecnica(pl);
		AfirmarTc("confirmar grava a copia por cima (`CreateCustomSkill`, `:1211`)",
				  pl.Customizadas[0].Nome == "Ajustada"
				  && Math.Abs(pl.Customizadas[0].BaseDano - (danoAntes + 0.1)) < 1e-9
				  && pl.Customizadas.Count == 1,
				  $"{pl.Customizadas[0].Nome} {pl.Customizadas[0].BaseDano}");

		// O TIPO NAO MUDA DEPOIS DE PRONTA (`:1205`).
		EditarTecnica(pl, "1");
		EscutaDeAvisos = [];
		TipoDaTecnica(pl, "blast");
		AfirmarTc("o tipo de uma tecnica pronta nao muda, e a recusa e dita",
				  pl.Mesa!.Tipo == TipoDeProjetil.Beam && EscutaDeAvisos.Count > 0,
				  string.Join(" | ", EscutaDeAvisos));
		EscutaDeAvisos = null;
		CancelarMesa(pl);

		TrocarDeTipoNaoDaPontoDeGraca(pl);
		LimparTudoDaBancada();
	}

	/// <summary>
	/// ============================ TROCAR DE TIPO NAO IMPRIME PONTO ============================
	/// Este e um buraco que ESTA IMPLEMENTACAO teve, e nao o DM: os modificadores de raio so existem
	/// no Beam, entao sair do Beam tem que desfaze-los -- e a primeira versao desfazia com o
	/// resultado IGNORADO (`Aplicar(..., out _)`). Rebaixar o alcance rende pontos; gastar esses
	/// pontos em outra coisa e so entao trocar de tipo fazia o estorno nao caber, falhar calado, e a
	/// tecnica ficava com pontos que ninguem pagou.
	///
	/// A afirmacao vale pelos dois lados: o caminho que CABE tem que passar (e devolver os pontos do
	/// alcance comprado), e o que NAO cabe tem que ser recusado com motivo, sem mexer em nada.
	/// =====================================================================================
	/// </summary>
	private void TrocarDeTipoNaoDaPontoDeGraca(ServerPlayer pl)
	{
		// (a) O CAMINHO QUE CABE: alcance comprado volta pro padrao e devolve os pontos.
		CriarTecnica(pl);
		ComprarNaMesa(pl, $"{nameof(Compra.Alcance)}/25");
		ComprarNaMesa(pl, $"{nameof(Compra.CargaMenos)}");
		AfirmarTc("(raio) 25 tiles + carga curta = 6 pontos... que nao cabem",
				  pl.Mesa!.Gasto == 5 && Math.Abs(pl.Mesa.Alcance - 25) < 1e-9
				  && Math.Abs(pl.Mesa.CargaMinima - 1) < 1e-9,
				  $"gasto {pl.Mesa.Gasto} alcance {pl.Mesa.Alcance} carga {pl.Mesa.CargaMinima}");

		TipoDaTecnica(pl, "blast");
		AfirmarTc("virar bola desfaz o alcance e DEVOLVE os 5 pontos",
				  pl.Mesa!.Tipo == TipoDeProjetil.Blast && pl.Mesa.Gasto == 0
				  && Math.Abs(pl.Mesa.Alcance - TecnicaCustomizada.AlcancePadrao) < 1e-9
				  && !pl.Mesa.Carregavel,
				  $"gasto {pl.Mesa.Gasto} alcance {pl.Mesa.Alcance}");
		CancelarMesa(pl);

		// (b) O CAMINHO QUE NAO CABE: o alcance de 25 custou os 5 pontos, e depois um deles voltou pro
		// bolso alongando a carga -- entao desfazer o alcance quer devolver 5 num saldo de 4, e isso
		// afundaria o gasto abaixo do piso de zero.
		//
		// COM O SALDO NEGATIVO ISTO ERA OUTRO CENARIO (rebaixar o alcance rendia 5 e o estorno e que
		// nao cabia no TETO). O buraco que a afirmacao guarda e o mesmo dos dois jeitos: um estorno
		// pode falhar, e um estorno que falha calado deixa a tecnica com ajuste que ninguem pagou.
		CriarTecnica(pl);
		ComprarNaMesa(pl, $"{nameof(Compra.Alcance)}/25");   // -5  => gasto 5
		ComprarNaMesa(pl, nameof(Compra.CargaMais));         // +1  => gasto 4
		int gastoAntes = pl.Mesa!.Gasto;
		double alcanceAntes = pl.Mesa.Alcance;
		AfirmarTc("(raio) 25 tiles pagos e um ponto de volta na carga deixam o saldo em 4",
				  gastoAntes == 4 && Math.Abs(alcanceAntes - 25) < 1e-9
				  && Math.Abs(pl.Mesa.CargaMinima - 1.4) < 1e-9,
				  $"gasto {gastoAntes} alcance {alcanceAntes} carga {pl.Mesa.CargaMinima}");

		EscutaDeAvisos = [];
		TipoDaTecnica(pl, "blast");
		AfirmarTc("trocar de tipo com o estorno IMPAGAVEL e RECUSADO, e nao imprime ponto",
				  pl.Mesa!.Tipo == TipoDeProjetil.Beam && pl.Mesa.Gasto == gastoAntes
				  && Math.Abs(pl.Mesa.Alcance - alcanceAntes) < 1e-9
				  && EscutaDeAvisos.Count > 0,
				  $"tipo {pl.Mesa.Tipo} gasto {pl.Mesa.Gasto} (era {gastoAntes}) | "
				  + string.Join(" | ", EscutaDeAvisos));
		EscutaDeAvisos = null;
		CancelarMesa(pl);

		// (c) A CAIXINHA DE CARGA NAO E COBRADA NA TROCA. Ela nunca foi PAGA num raio
		// (`PickAttackType` a crava de graca, `:874`), entao desfazer o TEMPO nao pode cobrar o "+1"
		// do `ChargeAttackCheckmark`.
		CriarTecnica(pl);
		ComprarNaMesa(pl, nameof(Compra.DanoMais));    // gasto 1, pra financiar o degrau de carga
		ComprarNaMesa(pl, nameof(Compra.CargaMais));   // carga 1,4 -- devolveu o ponto, gasto 0
		TipoDaTecnica(pl, "guided");
		// O NUMERO E QUE PROVA: voltar UM degrau de carga cobra 1 (gasto 0 -> 1). Pela caixinha
		// (`CarregavelDesligar`) seriam 2 -- `(1,4-1)*2,5 = 1` mais o "+1" da caixinha --, e um gasto 2
		// aqui seria exatamente o sintoma de estar cobrando por um estorno que ninguem recebeu.
		AfirmarTc("a carga volta ao padrao pelos DEGRAUS (1 ponto), e nao pela caixinha (2)",
				  pl.Mesa!.Tipo == TipoDeProjetil.Guided && pl.Mesa.Gasto == 1
				  && Math.Abs(pl.Mesa.CargaMinima - TecnicaCustomizada.CargaPadrao) < 1e-9,
				  $"gasto {pl.Mesa.Gasto} carga {pl.Mesa.CargaMinima}");
		CancelarMesa(pl);
	}

	// =====================================================================
	// 4) O DISCO
	// =====================================================================
	/// <summary>
	/// ============================ ELAS ATRAVESSAM O DISCO? ============================
	/// Esta e a checagem que uma bancada de `Core` NAO faz, e ela ja pegaria um defeito real deste
	/// projeto duas vezes: as cores de roupa foram escritas e usadas por meses sem NUNCA persistir
	/// (campo `readonly` que o `System.Text.Json` ignorava calado), e os `Limiares` sumiam do save
	/// porque a linha de escrita nunca foi acrescentada ao `DeJogador`.
	///
	/// Uma tecnica e meia hora de fucar num painel. O sintoma de ela nao persistir seria "as vezes
	/// minhas tecnicas somem", que ninguem liga a um serializador.
	/// ============================================================================
	/// </summary>
	private void ElasAtravessamODisco()
	{
		GD.Print("[tecnica] -- 4) ELAS ATRAVESSAM O DISCO (pelo `AccountStore` de verdade)");

		ServerPlayer pl = ForjarInventor("Arquivista", CorredorLivre(4), bp: 5_000);
		CriarTecnica(pl);
		TipoDaTecnica(pl, "guided");
		TextoDaMesa(pl, "nome/Rastreadora");
		TextoDaMesa(pl, "desc/Persegue quem eu marcar.");
		TextoDaMesa(pl, "grito/Nao adianta correr!");
		AlternarGrito(pl, "grito");
		// QUATRO de potencia primeiro: o `KiMais` devolve 1 e o `StaminaLigar` devolve 2, e desde o piso
		// em zero eles precisam ter esses pontos gastos pra sequer passar. Sem isso os dois seriam
		// recusados e a tecnica iria pro disco SEM folego -- e a afirmacao de baixo, que compara ida com
		// volta, ficaria verde comparando dois "false".
		for (int i = 0; i < 4; i++) ComprarNaMesa(pl, nameof(Compra.DanoMais));
		ComprarNaMesa(pl, nameof(Compra.KiMais));
		ComprarNaMesa(pl, nameof(Compra.StaminaLigar));
		AfirmarTc("a que vai pro disco tem folego, Ki caro e saldo 1 -- nenhum campo no valor de um `new`",
				  pl.Mesa is { UsaStamina: true, Gasto: 1 } && Math.Abs(pl.Mesa.CustoKi - 60) < 1e-9,
				  pl.Mesa == null ? "mesa fechada" : $"gasto {pl.Mesa.Gasto} folego {pl.Mesa.UsaStamina}");
		SalvarTecnica(pl);

		TecnicaCustomizada antes = pl.Customizadas[0];

		string pasta = Path.Combine(Path.GetTempPath(), "jandirus_tecnicas_" + Guid.NewGuid().ToString("N"));
		try
		{
			var loja = new AccountStore(pasta);
			var conta = new AccountSave { Conta = "bancada_tecnicas" };
			conta.Slots[0] = AccountStore.DeJogador(pl, 0);
			loja.Gravar(conta);

			CharacterSave? volta = loja.Carregar("bancada_tecnicas")?.Slots[0];
			AfirmarTc("a conta e o slot voltam do disco", volta != null);
			AfirmarTc("...com a lista de tecnicas dentro (a linha em `DeJogador` existe)",
					  volta?.Customizadas is { Count: 1 },
					  volta?.Customizadas == null ? "nulo" : $"{volta.Customizadas.Count}");

			TecnicaCustomizada? depois = volta?.Customizadas?[0];
			AfirmarTc("...com o TIPO, o nome, a descricao e o grito intactos",
					  depois != null && depois.Tipo == antes.Tipo && depois.Nome == antes.Nome
					  && depois.Desc == antes.Desc && depois.Grito == antes.Grito && depois.DizGrito,
					  depois == null ? "nulo" : $"{depois.Tipo}/{depois.Nome}/{depois.Grito}");
			AfirmarTc("...e com os NUMEROS e os PONTOS GASTOS, que e o que doi perder",
					  depois != null && Math.Abs(depois.BaseDano - antes.BaseDano) < 1e-9
					  && Math.Abs(depois.CustoKi - antes.CustoKi) < 1e-9
					  && depois.UsaStamina == antes.UsaStamina
					  && Math.Abs(depois.CustoStamina - antes.CustoStamina) < 1e-9
					  && depois.Gasto == antes.Gasto,
					  depois == null ? "nulo" : $"dano {depois.BaseDano} ki {depois.CustoKi} gasto {depois.Gasto}");

			// A VOLTA PELO CAMINHO DE PRODUCAO: e `PrepararCustomizadas` que le, e nao o teste.
			var renascido = new ServerPlayer { Id = 1, Ficha = pl.Ficha };
			PrepararCustomizadas(renascido, volta);
			AfirmarTc("...e o `PrepararCustomizadas` a devolve pro corpo, marcada como pronta",
					  renascido.Customizadas.Count == 1 && renascido.Customizadas[0].Criada
					  && renascido.Customizadas[0].Verbo == "Custom_Attack1",
					  $"{renascido.Customizadas.Count}");

			// ============ SAVE ANTIGO: CAMPO NULO, E SEM RAMO DE MIGRACAO ============
			// O save escrito antes deste sistema nao tem o campo. Ele tem que entrar como quem nunca
			// inventou nada -- que e a MESMA coisa --, e nao explodir num `foreach` sobre nulo.
			var antigo = new CharacterSave { Nome = "Velho" };
			var velho = new ServerPlayer { Id = 2, Ficha = pl.Ficha };
			PrepararCustomizadas(velho, antigo);
			AfirmarTc("save ANTIGO (campo nulo) entra sem migracao e sem tecnica nenhuma",
					  velho.Customizadas.Count == 0);

			// E O JSON DELE NAO GANHA LIXO: sem tecnica, o campo sai NULO do `DeJogador` -- que e o
			// que mantem o save de quem nunca abriu a mesa exatamente como era.
			AfirmarTc("...e quem nao inventou nada continua com o campo nulo no disco",
					  AccountStore.DeJogador(velho, 0).Customizadas == null);
		}
		catch (Exception e)
		{
			AfirmarTc("as tecnicas atravessam o disco", false, e.Message);
		}
		finally
		{
			try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
			catch (Exception e) { GD.Print($"[tecnica] nao consegui apagar {pasta}: {e.Message}"); }
		}

		LimparTudoDaBancada();
	}

	// =====================================================================
	// 5) AS TRES DISPARAM
	// =====================================================================
	/// <summary>
	/// O TIRO, PELO MOTOR DA CAMADA 1. Nao ha um segundo projetil: a receita da tecnica entra pelo
	/// mesmo <c>Disparar</c>/<c>Canalizar</c> que o `Ki_Wave` e o `Basic_Blast` usam.
	/// </summary>
	private void AsTresDisparam()
	{
		GD.Print("[tecnica] -- 5) AS TRES DISPARAM, E OS NUMEROS COMPRADOS CHEGAM NO TIRO");

		// ---------------------------------------------------------------- bola
		Vec2 chao = CorredorLivre(24);
		ServerPlayer pl = ForjarInventor("Atirador", chao, bp: 5_000);
		pl.Facing = Facing.East;

		CriarTecnica(pl);
		TipoDaTecnica(pl, "blast");
		TextoDaMesa(pl, "nome/Bola Pesada");
		ComprarNaMesa(pl, nameof(Compra.DanoMais));
		ComprarNaMesa(pl, nameof(Compra.DanoMais));
		ComprarNaMesa(pl, $"{nameof(Compra.VelocidadeMais)}");
		SalvarTecnica(pl);

		TecnicaCustomizada bola = pl.Customizadas[0];
		double kiAntes = pl.Ficha.Ki;
		int vivosAntes = ProjeteisDaZona(pl.Zone.Hash).Count;

		AfirmarTc("o verbo dela e `Custom_Attack1` e o despacho o reconhece",
				  UsarTecnicaCustomizada(pl, "Custom_Attack1"));

		List<Projetil> lista = ProjeteisDaZona(pl.Zone.Hash);
		AfirmarTc("...e um projetil de verdade nasceu", lista.Count == vivosAntes + 1);
		Projetil p = lista[^1];

		AfirmarTc("...do tipo comprado, com o nome que o jogador deu",
				  p.Tipo == TipoDeProjetil.Blast && p.Nome == "Bola Pesada", $"{p.Tipo}/{p.Nome}");
		AfirmarTc("...com o `base_damage` de 1,0 que ele pagou 2 pontos pra ter",
				  Math.Abs(p.BaseDano - 1.0) < 1e-9, $"{p.BaseDano}");
		AfirmarTc("...e com a VELOCIDADE 2 virando o atraso do DM (`max(1, round(4-speed))`)",
				  Math.Abs(p.SegundosPorTile - Projetil.AtrasoDeBola(2)) < 1e-9,
				  $"{p.SegundosPorTile:0.###} vs {Projetil.AtrasoDeBola(2):0.###}");
		AfirmarTc("...e o Ki cobrado foi `ki_cost * BaseDrain` (`:410`)",
				  Math.Abs((kiAntes - pl.Ficha.Ki) - bola.CustoKi * pl.Ficha.BaseDrain()) < 1e-6,
				  $"tirou {kiAntes - pl.Ficha.Ki:0.##}");

		// A BOLA ACERTA, E QUEM DECIDE E O SERVIDOR -- pelo mesmo `Acertar` da camada 1.
		ServerPlayer vitima = Forjar("Vitima", new Vec2(p.Pos.X + 200, chao.Y), bp: 500);

		// ============================ O DADO DA DEFLEXAO SAI DE CIMA DA MESA ============================
		// ATE 2026-09-02 ESTA PROVA ERA UMA MOEDA, e ela caiu: uma rodada de dez saiu vermelha com
		// `fim Defletido / vida 100 -> 100` e as tres seguintes deram verde. Nao havia defeito nenhum
		// no jogo -- o que a linha de baixo estava medindo era o SORTEIO DE DEFLEXAO DE PRODUCAO.
		//
		// ---- ONDE MORA O DADO ----
		// No `Acertar` de `GameServer.Projeteis.cs` (o passo 3 dele): a chance sai de
		// `DanoDeKi.ChanceDeDeflexao` (`Core/Combat/DanoDeKi.cs`), que e
		//
		//     (Ekidef * max(expressedBP,1) * max(Ekiskill,Etechnique) * max(kidefenseskill/10,1))
		//     / (BP_do_tiro * mods * basedamage)                            (`objects.dm:333`)
		//
		// em PORCENTO, sorteada DUAS vezes por impacto: `prob(chance/2)` e a deflexao barata (o corpo
		// sai da linha: a bola acaba ali sem dano, `Apagou`) e `prob(chance)` e a cara, que em 2026-09-02 MATAVA o
		// tiro com `FimDeProjetil.Defletido`. Ela dispara em todo impacto contra quem NAO esta nocauteado nem
		// atordoado e tem 5 de Ki -- ou seja, contra a vitima desta prova, que e um corpo inteiro de pe.
		// (A ESCADA DE 2026-10-12, `KiContraCorpo`: quem e parede pro tiro nem e sorteado, e a deflexao cara pede o
		// dobro do poder dele -- a vitima daqui, com um decimo do poder do atirador, hoje so pode sair de raspao. De
		// 2026-10-08 ate esse dia o sorteio so acontecia acima do corte dos fracos.)
		// MEDIDO com os corpos exatos daqui (atirador 5.000, vitima 500, `base_damage` 1,0): 0,0999%
		// por impacto. (Em 2026-09-02 o raspao ainda fazia o laco de sub-passos do `AndarProjetil` sortear
		// de novo dentro da janela de 16 px; desde 2026-10-08 e um sorteio por encontro -- `--projetilteste` 15.)
		//
		// ---- POR QUE DESLIGAR ASSIM, E NAO DE OUTRO JEITO ----
		// O precedente e o `RaioDaBancada` da `--projetilteste` (`GameServer.ProjeteisTeste.cs`): a receita da
		// bancada nasce com `Deflectivel = false` *"porque um sorteio no meio da medicao mediria o dado"* -- o
		// mesmo motivo pelo qual o `Dupla` (`GameServer.BancadaComum.cs:124`) desliga o bloqueio.
		// Aqui a RECEITA nao e nossa: ela sai de `TecnicaCustomizada.Receita()`, e o comentario de la
		// (`Core/Skills/TecnicaCustomizada.cs:258`) diz por que `Deflectivel` fica no padrao -- o painel
		// do DM nao vende esse botao, e escrever `false` la daria a todo jogador uma tecnica que
		// ninguem consegue defletir. Entao o knob e virado no PROJETIL desta prova, que e o mais perto
		// que da pra chegar do precedente sem mexer em producao: mesmo campo, mesma razao, so no unico
		// lugar que a bancada alcanca.
		//
		// O CRITERIO DA AFIRMACAO NAO MUDOU: ela continua exigindo `!Vivo && Fim == Acertou && vida
		// caiu`. O que mudou foi de onde vem a resposta -- do jogo, e nao do dado.
		//
		// A CHANCE CRUA E LIDA ANTES, e ela e a prova de que isto NAO afrouxou nada: se um dia ela
		// vier zero, e porque a vitima deixou de saber defender (corpo de bancada diferente do corpo
		// do jogo), e a linha do placar la embaixo fica vermelha por isso.
		// ==============================================================================================
		double chanceCrua = DanoDeKi.ChanceDeDeflexao(vitima.Ficha, p.Bp, p.ModsAgora(), p.BaseDano,
													  vitima.Combate.Bloqueando);
		p.Deflectivel = false;

		double vidaAntes = vitima.Combate.Corpo.Vida();
		EscutaDeGolpes = [];
		List<string> noVoo = Ouvir(() =>
		{
			for (int i = 0; i < 300 && p.Vivo; i++) TickDosProjeteis(Protocol.TickSeconds);
		});
		List<Protocol.HitEvent> relatosDoVoo = EscutaDeGolpes.Where(g => g.Cheio).Select(g => LerGolpe(g.Fio)).ToList();
		EscutaDeGolpes = null;
		AfirmarTc("...ela morre em quem acerta, e a vitima perde vida",
				  !p.Vivo && p.Fim == FimDeProjetil.Acertou && vitima.Combate.Corpo.Vida() < vidaAntes,
				  $"fim {p.Fim} / vida {vidaAntes:0.#} -> {vitima.Combate.Corpo.Vida():0.#}");

		// A LINHA QUE PROVA O MECANISMO, e nao "nao caiu nesta rodada". Ela junta as tres coisas que
		// tornam o caminho da deflexao INALCANCAVEL com esta receita:
		//   1. o dado EXISTE (`chanceCrua > 0`): a vitima nao foi enfraquecida pra prova passar;
		//   2. o projetil que voou tinha `Deflectivel = false`, e com ele o `Acertar` zera a chance
		//      na porta (`GameServer.Projeteis.cs:1192`);
		//   3. `Sorteio(0)` e falso pra QUALQUER rolagem -- o `porcento > 0` corta antes de tocar no
		//      `_rng` (`GameServer.Projeteis.cs:1567`). Chamar o sorteio de producao com zero nao
		//      consome numero nenhum do gerador, entao esta linha nao move o dado das provas seguintes.
		// E a SONDA de runtime junto: nenhum relato do voo saiu como ESQUIVA. A deflexao BARATA (o raspao) era
		// uma fala ate 2026-09-25 e agora e o relato `Esquivou` do golpe -- o dono pediu que dano e bloqueio nao
		// virassem texto --, e a CARA termina em `Defletido`, que a linha de cima ja recusa (ela exige `Acertou`).
		// As duas metades sao necessarias: o relato sozinho seria so mais uma rodada; o knob sozinho nao
		// mostraria que o caminho calou.
		AfirmarTc($"...e o DADO DA DEFLEXAO estava desligado PELO MECANISMO: a chance crua era "
				+ $"{chanceCrua:0.####}% por impacto e `Deflectivel = false` a zera na porta do `Acertar`",
				  chanceCrua > 0 && !p.Deflectivel && !Sorteio(0) && relatosDoVoo.Count > 0
				  && relatosDoVoo.All(h => (Desfecho)h.Desfecho != Desfecho.Esquivou),
				  $"chance {chanceCrua:0.#####}% / deflectivel {p.Deflectivel} / relatos: "
				  + string.Join(" | ", relatosDoVoo.Select(h => (Desfecho)h.Desfecho)) + $" / falas: {string.Join(" | ", noVoo)}");

		LimparTudoDaBancada();

		// ---------------------------------------------------------------- raio
		chao = CorredorLivre(24);
		pl = ForjarInventor("Raiador", chao, bp: 5_000);
		pl.Facing = Facing.East;
		CriarTecnica(pl);
		TextoDaMesa(pl, "nome/Raio Comprido");
		ComprarNaMesa(pl, $"{nameof(Compra.Alcance)}/25");
		SalvarTecnica(pl);

		AfirmarTc("o raio nasce como CANAL, e nao como tiro (a carga do DM)",
				  UsarTecnicaCustomizada(pl, "Custom_Attack1") && _canais.ContainsKey(pl.Id)
				  && ProjeteisDaZona(pl.Zone.Hash).Count == 0);
		AfirmarTc("...e enquanto carrega o corpo fica PLANTADO (o `canmove = 0`, `beams.dm:294`)",
				  !PodeMexerOCorpo(pl));

		// ============================ A CARGA FECHA E FICA NA MAO (dono, playtest de 2026-10-12) ============================
		// *"mesmo sem essa opcao selecionada o personagem ta soltando o beam automaticamente quando ele carrega o
		// minimo necessario pra soltar ele"*. Este raio NAO comprou o "sai sozinho" (os 5 pontos foram no alcance):
		// passado o tempo de carga com folga, a cabeca nao pode ter nascido. E o `charging` do DM depois do limiar,
		// que so o segundo aperto do verb transforma em `beaming` (`customattacks.dm:411-420`).
		// ===================================================================================================================
		double cargaDoRaio = Projetil.SegundosDeCarga(pl.Customizadas[0].CargaMinima, pl.Ficha);
		int tiquesDaCarga = (int)Math.Ceiling(cargaDoRaio / Protocol.TickSeconds);
		void PassarACarga()
		{
			for (int i = 0; i < tiquesDaCarga * 4 + 30; i++)
			{
				TickDosCanaisDeKi(Protocol.TickSeconds);
				TickDosProjeteis(Protocol.TickSeconds);
			}
		}

		List<string> naCarga = Ouvir(PassarACarga);
		AfirmarTc($"a carga de {cargaDoRaio:0.##}s FECHA e o raio NAO sai sozinho: fica na mao, com o corpo ainda plantado",
				  _canais.TryGetValue(pl.Id, out CanalDeKi? segurado) && segurado.Segurando && !segurado.Atirando
				  && ProjeteisDaZona(pl.Zone.Hash).Count == 0 && !PodeMexerOCorpo(pl),
				  $"canal {_canais.ContainsKey(pl.Id)}, tiros {ProjeteisDaZona(pl.Zone.Hash).Count}");
		AfirmarTc("...e o jogador e avisado UMA vez de que a carga fechou e de como soltar",
				  naCarga.Count(a => a.Contains("aperte de novo", StringComparison.OrdinalIgnoreCase)) == 1,
				  string.Join(" | ", naCarga));
		AfirmarTc("...o SEGUNDO aperto do verb solta o raio, e o canal passa a atirar",
				  UsarTecnicaCustomizada(pl, "Custom_Attack1") && ProjeteisDaZona(pl.Zone.Hash).Count == 1
				  && _canais.TryGetValue(pl.Id, out CanalDeKi? solto) && solto.Atirando && !solto.Segurando,
				  $"tiros {ProjeteisDaZona(pl.Zone.Hash).Count}");
		lista = ProjeteisDaZona(pl.Zone.Hash);
		AfirmarTc("...depois do segundo aperto o raio SAI", lista.Count == 1, $"{lista.Count}");
		if (lista.Count == 1)
		{
			Projetil r = lista[0];
			AfirmarTc("...com o alcance de 25 tiles que custou 5 pontos",
					  Math.Abs(r.MaxDistancia - 25) < 1e-9, $"{r.MaxDistancia}");
			AfirmarTc("...e com o atraso de RAIO (`beamspeed = 1/speed`), que nao e o da bola",
					  Math.Abs(r.SegundosPorTile - Projetil.AtrasoDeRaio(1)) < 1e-9,
					  $"{r.SegundosPorTile:0.###}");
		}

		// APERTAR DE NOVO SOLTA -- o `if(beaming) stopbeaming()` de todo verbo de raio.
		AfirmarTc("o TERCEIRO aperto fecha a mao: o raio se apaga e o corpo volta a andar",
				  UsarTecnicaCustomizada(pl, "Custom_Attack1") && !_canais.ContainsKey(pl.Id)
				  && PodeMexerOCorpo(pl));

		LimparTudoDaBancada(manter: [pl]);

		// ANTES DE A CARGA FECHAR, o mesmo aperto DESFAZ -- `else if(charging&&accum<10*chargedelay/3) stopcharging()`.
		pl.Ficha.Ki = pl.Ficha.MaxKi;   // o tanque de volta: o que se mede e o aperto, e nao a recusa por energia
		UsarTecnicaCustomizada(pl, "Custom_Attack1");
		TickDosCanaisDeKi(Protocol.TickSeconds);
		bool carregando = _canais.TryGetValue(pl.Id, out CanalDeKi? cedo) && !cedo.Segurando && !cedo.Atirando;
		AfirmarTc("apertar de novo ANTES de a carga fechar desfaz a carga: nenhum raio nasce e o corpo volta a andar",
				  carregando && UsarTecnicaCustomizada(pl, "Custom_Attack1") && !_canais.ContainsKey(pl.Id)
				  && ProjeteisDaZona(pl.Zone.Hash).Count == 0 && PodeMexerOCorpo(pl),
				  $"carregando {carregando}, canal {_canais.ContainsKey(pl.Id)}");
		LimparTudoDaBancada(manter: [pl]);

		// O DEFEITO INJETADO: a carga segurada sai sozinha, como saia antes.
		CargaSeguradaSaiSozinhaDeTeste = true;
		try
		{
			pl.Ficha.Ki = pl.Ficha.MaxKi;
			UsarTecnicaCustomizada(pl, "Custom_Attack1");
			int nasceuSozinho = -1;
			for (int i = 1; i <= tiquesDaCarga * 4 + 30 && nasceuSozinho < 0; i++)
			{
				TickDosCanaisDeKi(Protocol.TickSeconds);
				TickDosProjeteis(Protocol.TickSeconds);
				if (ProjeteisDaZona(pl.Zone.Hash).Count > 0) nasceuSozinho = i;
			}
			AfirmarTc("(defeito injetado: a carga segurada sai sozinha) o raio nasce SEM o segundo aperto -- a prova de cima reprovaria",
					  nasceuSozinho > 0 && _canais.TryGetValue(pl.Id, out CanalDeKi? d) && d.Atirando,
					  $"nasceu no tique {nasceuSozinho}");
		}
		finally { CargaSeguradaSaiSozinhaDeTeste = false; }
		LimparTudoDaBancada();

		// ---------------------------------------------------------------- raio que SAI SOZINHO, e o grito do disparo
		// *"o botao de soltar o ki automaticamente ao carregar o ataque ta meio estranho tb, parece q o personagem nem
		// carrega o ataque"*: o `instantattack` ZERAVA a carga. No DM ele so dispensa o segundo aperto -- o raio
		// continua esperando a carga minima (`customattacks.dm:461-471` + `beams.dm:52-55`).
		// *"colocar pra ele gritar uma frase custom ao soltar o beam n ta funcionando, ele grita o nome da tecnica"*:
		// o disparo so sabia gritar o nome da receita; o do DM e o `S.shout` (`customattacks.dm:412-413`).
		pl = ForjarInventor("Gritador", CorredorLivre(24), bp: 5_000);
		pl.Facing = Facing.East;
		CriarTecnica(pl);
		TextoDaMesa(pl, "nome/Raio Pronto");
		ComprarNaMesa(pl, nameof(Compra.InstantaneoLigar));
		AlternarGrito(pl, "grito");
		TextoDaMesa(pl, "grito/TOMA ISSO");
		SalvarTecnica(pl);
		TecnicaCustomizada pronto = pl.Customizadas[0];
		double cargaDoPronto = Projetil.SegundosDeCarga(pronto.CargaMinima, pl.Ficha);
		int tiquesDoPronto = (int)Math.Ceiling(cargaDoPronto / Protocol.TickSeconds);

		// APERTA UMA VEZ E ESPERA: devolve o tique em que a cabeca nasceu (-1 = nao nasceu) e o que o corpo falou.
		(int NasceuNoTique, List<string> Falas) ApertarEEsperar()
		{
			LimparTudoDaBancada(manter: [pl]);
			pl.Ficha.Ki = pl.Ficha.MaxKi;   // o tanque de volta: o que se mede e a carga e o grito
			_ultimaFala.Remove(pl.Id);
			var antes = EscutaDeFalas;
			EscutaDeFalas = [];
			try
			{
				UsarTecnicaCustomizada(pl, "Custom_Attack1");
				int nasceu = -1;
				for (int i = 1; i <= tiquesDoPronto * 4 + 30 && nasceu < 0; i++)
				{
					TickDosCanaisDeKi(Protocol.TickSeconds);
					TickDosProjeteis(Protocol.TickSeconds);
					if (ProjeteisDaZona(pl.Zone.Hash).Count > 0) nasceu = i;
				}
				return (nasceu, EscutaDeFalas.Where(f => f.Quem == pl.Id).Select(f => f.Texto).ToList());
			}
			finally { EscutaDeFalas = antes; }
		}

		(int nasceuNoTique, List<string> gritos) = ApertarEEsperar();
		AfirmarTc($"com o 'sai sozinho' ({TecnicaCustomizada.PrecoDoInstantaneo} pontos) o raio CARREGA os mesmos {cargaDoPronto:0.##}s de qualquer raio e sai SEM o segundo aperto",
				  pronto.Instantaneo && nasceuNoTique >= tiquesDoPronto && nasceuNoTique <= tiquesDoPronto + 1,
				  $"nasceu no tique {nasceuNoTique}; a carga sao {tiquesDoPronto} tiques");
		AfirmarTc("...e ao SAIR ele grita a frase que o jogador escreveu, e nao o nome da tecnica",
				  gritos.SequenceEqual(["TOMA ISSO"]), string.Join(" | ", gritos));

		// O GRITO DA CARGA E O DO DISPARO SAEM OS DOIS, mesmo com a carga mais curta que o intervalo entre falas.
		EditarTecnica(pl, "1");
		AlternarGrito(pl, "gritocarga");
		TextoDaMesa(pl, "gritocarga/La vai");
		ComprarNaMesa(pl, nameof(Compra.CargaMenos));
		ComprarNaMesa(pl, nameof(Compra.CargaMenos));
		SalvarTecnica(pl);
		double cargaCurta = Projetil.SegundosDeCarga(pronto.CargaMinima, pl.Ficha);
		(_, gritos) = ApertarEEsperar();
		AfirmarTc($"com a carga de {cargaCurta:0.##}s (mais curta que os {MsEntreFalas} ms entre duas falas) o grito da CARGA e o do DISPARO saem os dois, nessa ordem",
				  cargaCurta * 1000 < MsEntreFalas && gritos.SequenceEqual(["La vai", "TOMA ISSO"]),
				  string.Join(" | ", gritos));

		// O DEFEITO INJETADO: o disparo volta a gritar o nome.
		GritoDaMesaIgnoradoDeTeste = true;
		try
		{
			(_, gritos) = ApertarEEsperar();
			AfirmarTc("(defeito injetado: o grito da mesa ignorado) o raio grita o NOME -- a prova de cima reprovaria",
					  gritos.Exists(g => g.Contains("Raio Pronto", StringComparison.Ordinal)) && !gritos.Contains("TOMA ISSO"),
					  string.Join(" | ", gritos));
		}
		finally { GritoDaMesaIgnoradoDeTeste = false; }

		// E A CAIXINHA DESLIGADA CONTINUA COMO ERA: o raio grita o nome dele.
		EditarTecnica(pl, "1");
		AlternarGrito(pl, "grito");
		AlternarGrito(pl, "gritocarga");
		SalvarTecnica(pl);
		(_, gritos) = ApertarEEsperar();
		AfirmarTc("com as duas caixinhas de grito desligadas, o raio grita o nome dele (como todo raio do jogo)",
				  !pronto.DizGrito && gritos.SequenceEqual(["Raio Pronto!!"]), string.Join(" | ", gritos));

		LimparTudoDaBancada();

		// ---------------------------------------------------------------- teleguiado
		chao = CorredorLivre(24);
		pl = ForjarInventor("Cacador", chao, bp: 5_000);
		pl.Facing = Facing.East;
		ServerPlayer presa = Forjar("Presa", new Vec2(chao.X + 300, chao.Y), bp: 500);
		pl.AlvoId = presa.Id;

		CriarTecnica(pl);
		TipoDaTecnica(pl, "guided");
		TextoDaMesa(pl, "nome/Farejadora");
		SalvarTecnica(pl);
		UsarTecnicaCustomizada(pl, "Custom_Attack1");

		lista = ProjeteisDaZona(pl.Zone.Hash);
		AfirmarTc("o teleguiado sai marcando o alvo escolhido",
				  lista.Count == 1 && lista[0].Alvo == presa.Id,
				  lista.Count == 0 ? "nao saiu" : $"alvo {lista[0].Alvo}");

		// ---------------------------------------------------------------- o folego, que no DM nao valia
		// Ver a nota de `AtirarRaioCustom`: o `CustomShotOK` do original nunca e chamado pelo beam,
		// entao ligar estamina num raio la e dois pontos de graca. Aqui cobra.
		LimparTudoDaBancada();
		pl = ForjarInventor("Cansado", CorredorLivre(4), bp: 5_000);
		CriarTecnica(pl);
		TextoDaMesa(pl, "nome/Raio Suado");
		// O FOLEGO E TODO ESTORNO (2 pra ligar + 1 por degrau), entao ele abre com o orcamento inteiro
		// gasto -- e sai daqui com ele zerado. Sem os 4 primeiros, o piso recusaria os tres cliques e
		// o raio nao gastaria folego nenhum.
		for (int i = 0; i < 4; i++) ComprarNaMesa(pl, nameof(Compra.DanoMais));
		ComprarNaMesa(pl, nameof(Compra.StaminaLigar));
		ComprarNaMesa(pl, nameof(Compra.StaminaMais));
		ComprarNaMesa(pl, nameof(Compra.StaminaMais));   // 3 de folego, gasto 0
		SalvarTecnica(pl);

		double folegoAntes = pl.Ficha.stamina;
		UsarTecnicaCustomizada(pl, "Custom_Attack1");
		AfirmarTc("o RAIO tambem cobra folego (no DM o `CustomShotOK` nunca chegava no beam)",
				  Math.Abs((folegoAntes - pl.Ficha.stamina) - 3) < 1e-6,
				  $"tirou {folegoAntes - pl.Ficha.stamina:0.##}");

		FecharCanal(pl.Id, _canais[pl.Id], null);
		pl.Ficha.stamina = 1;
		EscutaDeAvisos = [];
		UsarTecnicaCustomizada(pl, "Custom_Attack1");
		AfirmarTc("...e sem folego ele e recusado com a frase do DM (`:488`)",
				  !_canais.ContainsKey(pl.Id)
				  && EscutaDeAvisos.Exists(a => a.Contains("cansado", StringComparison.OrdinalIgnoreCase)),
				  string.Join(" | ", EscutaDeAvisos));
		EscutaDeAvisos = null;

		LimparTudoDaBancada();
	}

	// =====================================================================
	// 6) O DESPACHO
	// =====================================================================
	private void ODespachoDoVerbo()
	{
		GD.Print("[tecnica] -- 6) O VERBO CHEGA, E O SLOT VAZIO E RECUSADO DIZENDO POR QUE");

		AfirmarTc("`Custom_Attack7` vira o id 7, e `Custom_Attack11` nao vira nada (o teto de 10)",
				  TecnicaCustomizada.IdDoVerbo("Custom_Attack7") == 7
				  && TecnicaCustomizada.IdDoVerbo("Custom_Attack11") == 0
				  && TecnicaCustomizada.IdDoVerbo("Ki_Wave") == 0
				  && TecnicaCustomizada.IdDoVerbo("Custom_Attack0") == 0);

		ServerPlayer pl = ForjarInventor("Vazio", CorredorLivre(4), bp: 5_000);
		EscutaDeAvisos = [];

		AfirmarTc("um verbo que nao e custom passa direto (nao e daqui)",
				  !UsarTecnicaCustomizada(pl, "Kamehameha"));

		AfirmarTc("um slot VAZIO e reconhecido como custom e recusado (o DM saia calado, `:402`)",
				  UsarTecnicaCustomizada(pl, "Custom_Attack3")
				  && EscutaDeAvisos.Count > 0
				  && ProjeteisDaZona(pl.Zone.Hash).Count == 0,
				  string.Join(" | ", EscutaDeAvisos));

		// UM RASCUNHO NAO ATIRA. A tecnica so existe depois do "Done" -- antes disso ela e uma
		// sombra, e uma sombra que dispara seria uma tecnica de graca (sem confirmar, sem gravar).
		CriarTecnica(pl);
		EscutaDeAvisos.Clear();
		UsarTecnicaCustomizada(pl, "Custom_Attack1");
		AfirmarTc("...e um RASCUNHO na mesa tambem nao atira",
				  ProjeteisDaZona(pl.Zone.Hash).Count == 0 && !_canais.ContainsKey(pl.Id));
		CancelarMesa(pl);

		// O COMANDO DESCONHECIDO COM PREFIXO `ca_` E DAQUI, e responde. Um `ca_qualquercoisa` que
		// caisse no `default` do `Verbo()` iria parar na guarda de admin e sairia calado.
		EscutaDeAvisos.Clear();
		AfirmarTc("um `ca_` desconhecido e reconhecido e respondido, em vez de sumir",
				  ComandoDeTecnicaCustomizada(pl, "ca_naoexiste", "") && EscutaDeAvisos.Count > 0,
				  string.Join(" | ", EscutaDeAvisos));
		AfirmarTc("...e um comando de outro sistema nao e capturado por engano",
				  !ComandoDeTecnicaCustomizada(pl, "quem", ""));

		EscutaDeAvisos = null;
		LimparTudoDaBancada();
	}

	// =====================================================================
	// 8) A MESA ABRE POR PARTES
	// =====================================================================
	/// <summary>
	/// CADA TIPO SO ABRE NA MESA DEPOIS DA TECNICA GENERICA DELE -- pedido do dono (2026-10-12), ver
	/// <c>TecnicaCustomizada.VerboQueAbre</c>. O corpo aqui e CRU (o <c>Forjar</c> puro), e as genericas chegam
	/// uma a uma, pelos caminhos de producao, pra cada porta ser medida fechada e depois aberta.
	/// </summary>
	private void AMesaAbrePorPartes()
	{
		GD.Print("[tecnica] -- 8) A MESA ABRE POR PARTES: a bola com a Bola de Ki, o raio com a Onda de Ki, a teleguiada com a Esfera Teleguiada");

		AfirmarTc("(palco) o catalogo de skills carregou -- e ele que responde quem sabe o que", _skills != null);
		AfirmarTc("a tabela: bola -> Basic_Blast, raio -> Ki_Wave, teleguiada -> Guided_Ball",
				  TecnicaCustomizada.VerboQueAbre(TipoDeProjetil.Blast) == "Basic_Blast"
				  && TecnicaCustomizada.VerboQueAbre(TipoDeProjetil.Beam) == "Ki_Wave"
				  && TecnicaCustomizada.VerboQueAbre(TipoDeProjetil.Guided) == "Guided_Ball");

		ServerPlayer pl = Forjar("Novato", CorredorLivre(4), bp: 5_000);
		bool Sabe(TipoDeProjetil t) => SabeTecnica(pl, TecnicaCustomizada.VerboQueAbre(t));
		string nomeDaBola = TecnicaCustomizada.NomeDaQueAbre(TipoDeProjetil.Blast),
			   nomeDoRaio = TecnicaCustomizada.NomeDaQueAbre(TipoDeProjetil.Beam),
			   nomeDaTeleguiada = TecnicaCustomizada.NomeDaQueAbre(TipoDeProjetil.Guided);

		// ---------------------------------------------------------------- sem nenhuma generica
		List<string> falas = Ouvir(() => CriarTecnica(pl));
		AfirmarTc("um corpo que nao sabe soltar ki NAO inventa nada: a mesa nem abre, e ele ouve a frase curta do dono (sem a lista do que abre o que)",
				  !Sabe(TipoDeProjetil.Blast) && !Sabe(TipoDeProjetil.Beam) && !Sabe(TipoDeProjetil.Guided)
				  && pl.Mesa == null && Disse(falas, TecnicaCustomizada.SemControleDeKi) && !Disse(falas, nomeDaBola) && !Disse(falas, nomeDoRaio)
				  && !Disse(falas, nomeDaTeleguiada), Ultimos(falas));

		TecnicaCustomizada.MesaSemPortaoDeTeste = true;
		try
		{
			CriarTecnica(pl);
			AfirmarTc("(defeito injetado: a mesa sem portao) o corpo cru inventa um RAIO -- o jogo de antes, e a prova de cima reprovaria",
					  pl.Mesa is { Tipo: TipoDeProjetil.Beam }, $"mesa {pl.Mesa?.Tipo}");
			CancelarMesa(pl);
		}
		finally { TecnicaCustomizada.MesaSemPortaoDeTeste = false; }

		// ---------------------------------------------------------------- so a Bola de Ki
		DarAGenericaDeBancada(pl, TipoDeProjetil.Blast);
		CriarTecnica(pl);
		AfirmarTc($"com {nomeDaBola} a mesa abre -- e o rascunho nasce BOLA, o unico tipo aberto",
				  Sabe(TipoDeProjetil.Blast) && !Sabe(TipoDeProjetil.Beam) && !Sabe(TipoDeProjetil.Guided)
				  && pl.Mesa is { Tipo: TipoDeProjetil.Blast, Carregavel: false }, $"mesa {pl.Mesa?.Tipo}");
		falas = Ouvir(() => TipoDaTecnica(pl, "beam"));
		AfirmarTc("...trocar pra RAIO e recusado, dizendo a generica que falta",
				  pl.Mesa is { Tipo: TipoDeProjetil.Blast } && Disse(falas, nomeDoRaio), Ultimos(falas));
		falas = Ouvir(() => TipoDaTecnica(pl, "guided"));
		AfirmarTc("...e pra TELEGUIADA tambem",
				  pl.Mesa is { Tipo: TipoDeProjetil.Blast } && Disse(falas, nomeDaTeleguiada), Ultimos(falas));
		TextoDaMesa(pl, "nome/Primeira Bola");
		SalvarTecnica(pl);
		AfirmarTc("...e a bola e confirmada", pl.Customizadas.Count == 1 && pl.Customizadas[0].Tipo == TipoDeProjetil.Blast);

		// ---------------------------------------------------------------- as outras duas portas, com o raio fechado
		// CONFIRMAR: o rascunho sobrevive entre comandos -- um raio na mesa de quem nao tem a generica (quem a
		// esqueceu com a mesa aberta, ou um pacote que a tela nao mandaria) nao vira tecnica.
		pl.Mesa = new TecnicaCustomizada { Id = 2 };
		pl.Mesa.PorTipo(TipoDeProjetil.Beam);
		falas = Ouvir(() => SalvarTecnica(pl));
		AfirmarTc($"CONFIRMAR um raio sem {nomeDoRaio} e recusado: a tecnica nao nasce",
				  pl.Customizadas.Count == 1 && Disse(falas, nomeDoRaio), Ultimos(falas));
		CancelarMesa(pl);

		// AJUSTAR: quem inventou um raio antes de o portao existir continua ATIRANDO com ele; so nao o redesenha.
		var antigo = new TecnicaCustomizada { Id = 2, Nome = "Raio Antigo", Criada = true };
		antigo.PorTipo(TipoDeProjetil.Beam);
		pl.Customizadas.Add(antigo);
		falas = Ouvir(() => EditarTecnica(pl, "2"));
		AfirmarTc($"AJUSTAR um raio antigo sem {nomeDoRaio} e recusado (a mesa nao abre)",
				  pl.Mesa == null && Disse(falas, nomeDoRaio), Ultimos(falas));
		AfirmarTc("...mas ATIRAR com ele continua valendo (o portao e da mesa, nao do disparo)",
				  UsarTecnicaCustomizada(pl, "Custom_Attack2") && _canais.ContainsKey(pl.Id));
		if (_canais.TryGetValue(pl.Id, out CanalDeKi? aberto)) FecharCanal(pl.Id, aberto, null);
		pl.Customizadas.Remove(antigo);

		// ---------------------------------------------------------------- com a Onda de Ki
		DarAGenericaDeBancada(pl, TipoDeProjetil.Beam);
		CriarTecnica(pl);
		AfirmarTc($"com {nomeDoRaio} o rascunho volta a nascer RAIO (o de sempre)",
				  Sabe(TipoDeProjetil.Beam) && pl.Mesa is { Tipo: TipoDeProjetil.Beam, Carregavel: true }, $"mesa {pl.Mesa?.Tipo}");
		falas = Ouvir(() => TipoDaTecnica(pl, "guided"));
		AfirmarTc($"...e a teleguiada continua fechada ate {nomeDaTeleguiada}",
				  !Sabe(TipoDeProjetil.Guided) && pl.Mesa is { Tipo: TipoDeProjetil.Beam } && Disse(falas, nomeDaTeleguiada), Ultimos(falas));

		// ---------------------------------------------------------------- com as tres
		DarAGenericaDeBancada(pl, TipoDeProjetil.Guided);
		TipoDaTecnica(pl, "guided");
		AfirmarTc($"com {nomeDaTeleguiada} os TRES tipos estao abertos",
				  Sabe(TipoDeProjetil.Guided) && pl.Mesa is { Tipo: TipoDeProjetil.Guided }, $"mesa {pl.Mesa?.Tipo}");
		CancelarMesa(pl);

		LimparTudoDaBancada();
	}

	// =====================================================================
	// 9) QUEM NUNCA CANSA NAO VENDE FOLEGO (dono, 2026-10-19)
	// =====================================================================
	/// <summary>
	/// A MESA NAO VENDE FOLEGO A QUEM TEM O VIGOR INFINITO -- ver <c>TecnicaCustomizada.VendeFolego</c>. Cada corpo abre a mesa
	/// com 4 pontos gastos (o folego so RENDE: sem saldo o piso o recusaria por outro motivo, e a regua ficaria verde por
	/// acidente) e pede o folego pelo funil de producao (`ca_comprar`, o texto que o clique manda). O Humano e o androide de
	/// ABSORCAO sao os controles: os dois cansam, e compram. O Humano MORTO tambem compra -- a regra e da raca (o dono escolheu):
	/// ele revive, e a tecnica volta a cobrar --, e o Majin morto tambem cansa.
	/// </summary>
	private void QuemNuncaCansaNaoVendeFolego()
	{
		GD.Print("[tecnica] -- 9) QUEM NUNCA CANSA NAO VENDE FOLEGO (dono, 2026-10-19): vigor infinito nao ganha ponto com o folego");

		ServerPlayer Inventor(string nome, Action<ServerPlayer> corpo)
		{
			ServerPlayer p = ForjarInventor(nome, CorredorLivre(4), bp: 5_000);
			corpo(p);
			CriarTecnica(p);
			for (int i = 0; i < 4; i++) ComandoDeTecnicaCustomizada(p, "ca_comprar", nameof(Compra.DanoMais));
			return p;
		}
		void Androide(ServerPlayer p, bool infinito)
		{
			p.Race = p.Ficha.Race = "Android";
			p.Ficha.AndroideInfinito = infinito;
			p.Ficha.AndroideAbsorcao = !infinito;
		}
		List<string> Pedir(ServerPlayer p, Compra c) => Ouvir(() => ComandoDeTecnicaCustomizada(p, "ca_comprar", c.ToString()));
		bool TemOFato(ServerPlayer p) => (FatosDe(p) & Jandirus.Core.Verbos.Fatos.VigorInfinito) != 0;
		// A REGUA: o pedido foi RECUSADO com a frase da regra, e a mesa ficou como estava (sem folego, os 4 gastos).
		bool Recusou(ServerPlayer p, List<string> falas) =>
			p.Mesa is { UsaStamina: false, Gasto: 4 } && Disse(falas, TecnicaCustomizada.SemFolegoPraVender);
		string Mesa(ServerPlayer p, List<string> falas) =>
			$"folego {p.Mesa?.UsaStamina}, gasto {p.Mesa?.Gasto}, custo {p.Mesa?.CustoStamina} | {Ultimos(falas)}";

		try
		{
			// ---------------------------------------------------------------- os controles: cansam, e compram
			ServerPlayer humano = Inventor("Suado", _ => { });
			List<string> falas = Pedir(humano, Compra.StaminaLigar);
			AfirmarTc("(controle) o HUMANO cansa: ligar o folego DEVOLVE os 2 pontos de sempre, e ele nao tem o fato do vigor infinito",
					  humano.Mesa is { UsaStamina: true, Gasto: 2 } && !TemOFato(humano) && !Disse(falas, TecnicaCustomizada.SemFolegoPraVender),
					  Mesa(humano, falas));
			ServerPlayer absorcao = Inventor("Coletor", p => Androide(p, infinito: false));
			falas = Pedir(absorcao, Compra.StaminaLigar);
			AfirmarTc("(controle) o androide de ABSORCAO cansa (a pergunta e o vigor, nao a raca): ele liga o folego e ganha os 2",
					  absorcao.Mesa is { UsaStamina: true, Gasto: 2 } && !TemOFato(absorcao), Mesa(absorcao, falas));

			// (2026-12-18, o pedido 448) O vigor do Majin agora e um custo real.
			ServerPlayer majin = Inventor("Rosa", p => p.Race = p.Ficha.Race = "Majin");
			falas = Pedir(majin, Compra.StaminaLigar);
			AfirmarTc("**O MAJIN LIGA O FOLEGO** e recebe os pontos de quem cansa",
					  majin.Mesa is { UsaStamina: true, Gasto: 2 } && !Disse(falas, TecnicaCustomizada.SemFolegoPraVender), Mesa(majin, falas));
			AfirmarTc("**O MAJIN NAO TEM O FATO DO VIGOR INFINITO**. A escolha continua visivel", !TemOFato(majin));
			ServerPlayer misto = Inventor("Rosa com Motor", p =>
			{
				p.Race = p.Ficha.Race = Jandirus.Core.Races.BioAndroids.Raca;
				p.Ficha.bio_dna_infinito = true;
				p.Ficha.bio_racas_dna = ["Android", "Majin"];
			});
			falas = Pedir(misto, Compra.StaminaLigar);
			AfirmarTc("O DNA Majin deixa o bio com motor gastar vigor e recuperar os dois pontos",
					  misto.Mesa is { UsaStamina: true, Gasto: 2 } && !TemOFato(misto), Mesa(misto, falas));

			ServerPlayer infinito = Inventor("Motor Perpetuo", p => Androide(p, infinito: true));
			falas = Pedir(infinito, Compra.StaminaLigar);
			AfirmarTc("**O ANDROIDE DE ENERGIA INFINITA NAO LIGA O FOLEGO** (o de absorcao, la em cima, liga)",
					  Recusou(infinito, falas), Mesa(infinito, falas));
			AfirmarTc("**O ANDROIDE DE ENERGIA INFINITA TEM O FATO** do vigor infinito", TemOFato(infinito));

			// (2026-12-18, o pedido 448) Mortos comuns ainda gastam vigor.
			ServerPlayer morto = Inventor("Defunto Suado", p => p.Ficha.dead = true);
			falas = Pedir(morto, Compra.StaminaLigar);
			AfirmarTc("**O HUMANO MORTO LIGA O FOLEGO** (a regra e da raca: ele revive, e a tecnica volta a cobrar), e nao tem o fato",
					  morto.Mesa is { UsaStamina: true, Gasto: 2 } && !TemOFato(morto) && !Disse(falas, TecnicaCustomizada.SemFolegoPraVender),
					  Mesa(morto, falas));
			// ...e o contra-exemplo, num morto de mesa intacta: contando o morto como raca (a primeira versao) a mesma regua reprova
			ServerPlayer outroMorto = Inventor("Outro Defunto", p => p.Ficha.dead = true);
			Jandirus.Core.Stats.Nutricao.MortoComoRacaDeTeste = true;
			try
			{
				falas = Pedir(outroMorto, Compra.StaminaLigar);
				AfirmarTc("(defeito injetado: o morto conta como raca de vigor infinito) o Humano morto e RECUSADO e ganha o fato -- a mesma regua REPROVA",
						  Recusou(outroMorto, falas) && TemOFato(outroMorto), Mesa(outroMorto, falas));
			}
			finally { Jandirus.Core.Stats.Nutricao.MortoComoRacaDeTeste = false; }

			// O MAJIN MORTO tambem gasta vigor
			ServerPlayer fantasma = Inventor("Fantasma Rosa", p => { p.Race = p.Ficha.Race = "Majin"; p.Ficha.dead = true; });
			falas = Pedir(fantasma, Compra.StaminaLigar);
			AfirmarTc("**O MAJIN MORTO TAMBEM LIGA O FOLEGO** e nao tem o fato",
					  fantasma.Mesa is { UsaStamina: true, Gasto: 2 } && !TemOFato(fantasma), Mesa(fantasma, falas));

			// (2026-12-18, o pedido 448) No defeito injetado a mesa vende ate ao androide que nunca cansa.
			TecnicaCustomizada.FolegoSemPortaoDeTeste = true;
			try
			{
				falas = Pedir(infinito, Compra.StaminaLigar);
				AfirmarTc("(defeito injetado: a mesa vende folego a quem nunca cansa) o androide liga o folego e recebe os 2",
						  !Recusou(infinito, falas) && infinito.Mesa is { UsaStamina: true, Gasto: 2 }, Mesa(infinito, falas));
			}
			finally { TecnicaCustomizada.FolegoSemPortaoDeTeste = false; }

			// ---------------------------------------------------------------- a tecnica que JA gastava folego
			// Feita pelo Core direto, como o disco devolve uma tecnica de antes da regra (ou o aluno recebe a do mestre).
			var antiga = new TecnicaCustomizada { Id = 2, Nome = "Suor de Antes", Criada = true };
			antiga.PorTipo(TipoDeProjetil.Blast);
			for (int i = 0; i < 4; i++) antiga.Aplicar(Compra.DanoMais, 0, out _);
			antiga.Aplicar(Compra.StaminaLigar, 0, out _);
			infinito.Customizadas.Add(antiga);
			EditarTecnica(infinito, "2");
			falas = Pedir(infinito, Compra.StaminaMais);
			AfirmarTc("**NEM SOBE O DEGRAU DO FOLEGO** de uma tecnica que ja o gastava (de antes da regra): o degrau tambem rende, e e recusado",
					  infinito.Mesa is { Id: 2, UsaStamina: true, Gasto: 2 } && Math.Abs(infinito.Mesa.CustoStamina - 1) < 1e-9
					  && Disse(falas, TecnicaCustomizada.SemFolegoPraVender), Mesa(infinito, falas));
			falas = Pedir(infinito, Compra.StaminaDesligar);
			AfirmarTc("...mas DESLIGA-LO continua aberto (cobra os 2 de volta): quem tem a tecnica de antes pode desfaze-la",
					  infinito.Mesa is { Id: 2, UsaStamina: false, Gasto: 4 }, Mesa(infinito, falas));
		}
		finally
		{
			TecnicaCustomizada.FolegoSemPortaoDeTeste = false;
			Jandirus.Core.Stats.Nutricao.MortoComoRacaDeTeste = false;
			LimparTudoDaBancada();
		}
	}

	/// <summary>
	/// (2026-12-18, o pedido 448) O robo testa Humano, Majin e androide com motor usando a mesma pergunta da mesa
	/// (`Nutricao.VigorInfinitoDaRaca`). O fato chega a tela pelo tique dos fatos, como em jogo. Falso = o corpo nao existe.
	/// </summary>
	internal bool CorpoNaMesa448(int id, string raca)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		pl.Race = pl.Ficha.Race = raca;
		pl.Ficha.AndroideInfinito = raca == "Android";
		return true;
	}
}

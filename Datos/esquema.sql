-- Esquema de Comercial Nova para PostgreSQL local.
-- Se ejecuta al iniciar la aplicacion (InicializadorBaseDatos). Es idempotente:
-- puede correrse varias veces sin borrar datos.

create extension if not exists pgcrypto;

create table if not exists usuarios (
    id          uuid primary key default gen_random_uuid(),
    correo      varchar(254) not null unique,
    clave_hash  text not null,
    nombres     varchar(80) not null check (char_length(btrim(nombres)) between 1 and 80),
    apellidos   varchar(80) not null check (char_length(btrim(apellidos)) between 1 and 80),
    rol         varchar(10) not null check (rol in ('admin', 'seller')),
    activo      boolean not null default true,
    creado_por  uuid references usuarios(id),
    creado_en   timestamptz not null default now()
);

create table if not exists marcas (
    id      bigint generated always as identity primary key,
    nombre  varchar(80) not null unique,
    activo  boolean not null default true
);

create table if not exists categorias (
    id      bigint generated always as identity primary key,
    nombre  varchar(80) not null unique,
    activo  boolean not null default true
);

create table if not exists productos (
    id              bigint generated always as identity primary key,
    sku             varchar(80) not null unique,
    nombre          varchar(200) not null check (char_length(btrim(nombre)) >= 3),
    descripcion     varchar(250),
    marca_id        bigint not null references marcas(id),
    categoria_id    bigint not null references categorias(id),
    precio          numeric(12,2) not null check (precio > 0),
    -- La restriccion impide existencias negativas aunque falle la aplicacion.
    stock           integer not null default 0 check (stock >= 0),
    stock_minimo    integer not null default 2 check (stock_minimo >= 0),
    imagen          varchar(2048),
    activo          boolean not null default true,
    -- Control de concurrencia optimista: cada edicion incrementa la version.
    version         integer not null default 1,
    creado_en       timestamptz not null default now(),
    actualizado_en  timestamptz not null default now()
);

create index if not exists ix_productos_nombre on productos (lower(nombre));

create table if not exists clientes (
    id              bigint generated always as identity primary key,
    identificacion  varchar(13) unique,
    nombre          varchar(150) not null,
    correo          varchar(254),
    telefono        varchar(20),
    creado_en       timestamptz not null default now()
);

-- Cabecera de la venta.
create table if not exists ventas (
    id            bigint generated always as identity primary key,
    -- UUID generado por el navegador: evita registrar dos veces la misma venta si se reintenta.
    solicitud_id  uuid not null unique,
    vendedor_id   uuid not null references usuarios(id),
    cliente_id    bigint references clientes(id),
    total         numeric(12,2) not null check (total > 0),
    estado        varchar(12) not null default 'completada' check (estado in ('completada', 'anulada')),
    creado_en     timestamptz not null default now()
);

create index if not exists ix_ventas_fecha on ventas (creado_en desc);
create index if not exists ix_ventas_vendedor on ventas (vendedor_id);

-- Detalle de la venta: una fila por producto.
create table if not exists detalles_ventas (
    id               bigint generated always as identity primary key,
    venta_id         bigint not null references ventas(id) on delete cascade,
    producto_id      bigint not null references productos(id),
    cantidad         integer not null check (cantidad > 0),
    precio_unitario  numeric(12,2) not null check (precio_unitario > 0),
    subtotal         numeric(12,2) not null check (subtotal > 0),
    unique (venta_id, producto_id)
);

-- Historial de existencias (kardex simple).
create table if not exists movimientos_stock (
    id              bigint generated always as identity primary key,
    producto_id     bigint not null references productos(id),
    tipo            varchar(10) not null check (tipo in ('entrada', 'venta', 'salida')),
    cantidad        integer not null check (cantidad > 0),
    stock_anterior  integer not null,
    stock_nuevo     integer not null check (stock_nuevo >= 0),
    motivo          varchar(400),
    venta_id        bigint references ventas(id),
    usuario_id      uuid not null references usuarios(id),
    creado_en       timestamptz not null default now()
);

create index if not exists ix_movimientos_producto on movimientos_stock (producto_id, id desc);

-- Resumen del panel administrativo. Devuelve JSON con las mismas claves que consume dashboard.js.
create or replace function dashboard_resumen(p_periodo text, p_pagina integer)
returns jsonb language plpgsql stable as $fn$
declare
    hoy date := (now() at time zone 'America/Guayaquil')::date;
    primer_dia date;
    desde timestamptz;
    hasta timestamptz;
    resultado jsonb;
begin
    if p_periodo is null or p_periodo not in ('hoy', 'semana', 'mes') or p_pagina is null or p_pagina < 1 then
        raise exception using errcode = '22023', message = 'FILTRO_INVALIDO';
    end if;
    primer_dia := case p_periodo
        when 'hoy' then hoy
        when 'semana' then hoy - (extract(isodow from hoy)::integer - 1)
        else date_trunc('month', hoy)::date end;
    desde := primer_dia::timestamp at time zone 'America/Guayaquil';
    hasta := (hoy + 1)::timestamp at time zone 'America/Guayaquil';

    with ventas_periodo as materialized (
        select v.* from ventas v where v.creado_en >= desde and v.creado_en < hasta
    ), ranking as (
        select p.id, p.nombre, p.precio, c.nombre as categoria,
               sum(d.cantidad) as unidades, sum(d.subtotal) as ingreso
        from detalles_ventas d
        join ventas_periodo v on v.id = d.venta_id and v.estado = 'completada'
        join productos p on p.id = d.producto_id
        left join categorias c on c.id = p.categoria_id
        group by p.id, p.nombre, p.precio, c.nombre
        order by sum(d.cantidad) desc, p.id
        limit 3
    ), diario as (
        select (v.creado_en at time zone 'America/Guayaquil')::date as dia, sum(v.total) as monto
        from ventas v
        where v.estado = 'completada'
          and v.creado_en >= (hoy - 6)::timestamp at time zone 'America/Guayaquil'
          and v.creado_en < hasta
        group by 1
    ), recientes as (
        select v.id::text as id, v.creado_en as date, v.total, v.estado as status,
               coalesce(nullif(trim(concat_ws(' ', u.nombres, u.apellidos)), ''), 'Perfil no disponible') as seller
        from ventas_periodo v
        left join usuarios u on u.id = v.vendedor_id
        order by v.creado_en desc, v.id desc
        limit 5 offset ((p_pagina - 1)::bigint * 5)
    )
    select jsonb_build_object(
        'period', p_periodo, 'from', desde, 'to', hasta, 'generatedAt', now(), 'page', p_pagina,
        'summary', jsonb_build_object(
            'salesTotal', (select coalesce(sum(total), 0) from ventas_periodo where estado = 'completada'),
            'salesCount', (select count(*) from ventas_periodo where estado = 'completada'),
            'productsCount', (select count(*) from productos where activo),
            'lowStockCount', (select count(*) from productos where activo and stock > 0 and stock <= stock_minimo),
            'outOfStockCount', (select count(*) from productos where activo and stock = 0)),
        'daily', (select jsonb_agg(jsonb_build_object('date', g.dia::date, 'amount', coalesce(d.monto, 0)) order by g.dia)
                  from generate_series((hoy - 6)::timestamp, hoy::timestamp, interval '1 day') g(dia)
                  left join diario d on d.dia = g.dia::date),
        'topProducts', coalesce((select jsonb_agg(jsonb_build_object('id', id::text, 'name', nombre, 'price', precio,
                  'category', categoria, 'units', unidades, 'revenue', ingreso) order by unidades desc, id) from ranking), '[]'::jsonb),
        'recentSales', coalesce((select jsonb_agg(to_jsonb(r) order by r.date desc, r.id::bigint desc) from recientes r), '[]'::jsonb),
        'totalRows', (select count(*) from ventas_periodo)
    ) into resultado;
    return resultado;
end $fn$;

create or replace function dashboard_venta(p_id bigint)
returns jsonb language sql stable as $fn$
    select jsonb_build_object('id', v.id::text, 'date', v.creado_en, 'total', v.total, 'status', v.estado,
        'seller', coalesce(nullif(trim(concat_ws(' ', u.nombres, u.apellidos)), ''), 'Perfil no disponible'),
        'customer', coalesce(c.nombre, 'Consumidor final'),
        'items', coalesce((select jsonb_agg(jsonb_build_object('name', coalesce(p.nombre, 'Producto no disponible'),
                'sku', p.sku, 'quantity', d.cantidad, 'price', d.precio_unitario, 'subtotal', d.subtotal) order by d.id)
            from detalles_ventas d left join productos p on p.id = d.producto_id where d.venta_id = v.id), '[]'::jsonb))
    from ventas v
    left join usuarios u on u.id = v.vendedor_id
    left join clientes c on c.id = v.cliente_id
    where v.id = p_id
$fn$;

-- Comentarios del diccionario de datos (sin acentos por convencion del equipo)
comment on table usuarios is 'Personas que ingresan al sistema: administradores y vendedores';
comment on column usuarios.id is 'Identificador unico del usuario';
comment on column usuarios.correo is 'Correo de acceso, se guarda en minusculas';
comment on column usuarios.clave_hash is 'Hash de la clave (PBKDF2), nunca la clave en texto plano';
comment on column usuarios.nombres is 'Nombres de la persona';
comment on column usuarios.apellidos is 'Apellidos de la persona';
comment on column usuarios.rol is 'admin = administrador, seller = vendedor';
comment on column usuarios.activo is 'Si es falso la persona no puede iniciar sesion';
comment on column usuarios.creado_por is 'Administrador que registro la cuenta';
comment on column usuarios.creado_en is 'Fecha y hora de registro';

comment on table marcas is 'Catalogo de marcas de los productos';
comment on column marcas.nombre is 'Nombre unico de la marca';
comment on column marcas.activo is 'Marca disponible para nuevos productos';

comment on table categorias is 'Catalogo de categorias de los productos';
comment on column categorias.nombre is 'Nombre unico de la categoria';
comment on column categorias.activo is 'Categoria disponible para nuevos productos';

comment on table productos is 'Productos que vende Comercial Nova';
comment on column productos.sku is 'Codigo unico del producto';
comment on column productos.nombre is 'Nombre comercial del producto';
comment on column productos.descripcion is 'Descripcion corta opcional';
comment on column productos.marca_id is 'Marca del producto';
comment on column productos.categoria_id is 'Categoria del producto';
comment on column productos.precio is 'Precio de venta unitario en dolares';
comment on column productos.stock is 'Existencias actuales, nunca puede ser negativo';
comment on column productos.stock_minimo is 'Cantidad a partir de la cual se considera stock bajo';
comment on column productos.imagen is 'Ruta o URL de la imagen del producto';
comment on column productos.activo is 'Si es falso el producto no se puede vender';
comment on column productos.version is 'Numero de version para control de concurrencia optimista';
comment on column productos.creado_en is 'Fecha de alta del producto';
comment on column productos.actualizado_en is 'Fecha de la ultima edicion';

comment on table clientes is 'Clientes registrados; una venta puede no tener cliente (consumidor final)';
comment on column clientes.identificacion is 'Cedula o RUC del cliente';
comment on column clientes.nombre is 'Nombre o razon social';
comment on column clientes.correo is 'Correo de contacto';
comment on column clientes.telefono is 'Telefono de contacto';

comment on table ventas is 'Cabecera de cada venta';
comment on column ventas.solicitud_id is 'UUID de la operacion enviado por el navegador para evitar duplicados';
comment on column ventas.vendedor_id is 'Usuario que registro la venta';
comment on column ventas.cliente_id is 'Cliente de la venta, nulo para consumidor final';
comment on column ventas.total is 'Suma de los subtotales del detalle';
comment on column ventas.estado is 'completada o anulada';
comment on column ventas.creado_en is 'Fecha y hora de la venta';

comment on table detalles_ventas is 'Detalle de cada venta: un renglon por producto';
comment on column detalles_ventas.venta_id is 'Cabecera a la que pertenece el renglon';
comment on column detalles_ventas.producto_id is 'Producto vendido';
comment on column detalles_ventas.cantidad is 'Unidades vendidas, mayor a cero';
comment on column detalles_ventas.precio_unitario is 'Precio tomado de la base de datos al momento de vender';
comment on column detalles_ventas.subtotal is 'cantidad por precio_unitario';

comment on table movimientos_stock is 'Historial de entradas y salidas de inventario';
comment on column movimientos_stock.tipo is 'entrada, venta o salida';
comment on column movimientos_stock.cantidad is 'Unidades del movimiento';
comment on column movimientos_stock.stock_anterior is 'Existencias antes del movimiento';
comment on column movimientos_stock.stock_nuevo is 'Existencias despues del movimiento';
comment on column movimientos_stock.motivo is 'Motivo u observacion del movimiento';
comment on column movimientos_stock.venta_id is 'Venta que origino el movimiento, si aplica';
comment on column movimientos_stock.usuario_id is 'Usuario responsable del movimiento';

comment on function dashboard_resumen(text, integer) is 'Indicadores del panel administrativo por periodo: hoy, semana o mes';
comment on function dashboard_venta(bigint) is 'Cabecera y detalle de una venta para el panel administrativo';

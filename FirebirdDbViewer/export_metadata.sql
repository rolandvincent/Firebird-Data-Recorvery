set list off;
set heading off;

select
    'relation_id,table_name,column_name,ordinal_position'
from rdb$database;

select
    cast(trim(cast(r.rdb$relation_id as varchar(20))) || ',' ||
    trim(r.rdb$relation_name) || ',' ||
    trim(rf.rdb$field_name) || ',' ||
    trim(cast(rf.rdb$field_position as varchar(20))) as varchar(500))
from rdb$relations r
join rdb$relation_fields rf
    on rf.rdb$relation_name = r.rdb$relation_name
where coalesce(r.rdb$system_flag, 0) = 0
order by r.rdb$relation_id, rf.rdb$field_position;
